using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiniGames.SnowySled
{
    public sealed class SnowySledGame : MonoBehaviour
    {
        private const int CenterLane = 1;
        private const float StumpSpeed = 170f;
        private const float EndOfLane = -130f;
        private const float SpawnGap = 0.20f;
        private const float HighlightAlpha = 0.19f;

        private static readonly float[] LanePositions = { -145f, 0f, 145f };
        private static readonly int[] ObstacleLanes = { 1, 2, 0, 2, 1, 0, 1, 2 };

        private enum RideState
        {
            Ready,
            Sliding,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _sled;
        [SerializeField] private RectTransform _stump;
        [SerializeField] private Button[] _laneButtons;
        [SerializeField] private Image[] _laneHighlights;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text _restartLabel;
        [SerializeField] private Button _restartButton;

        private readonly UnityAction[] _laneActions = new UnityAction[LanePositions.Length];
        private MiniGameWindow _window;
        private RideState _state;
        private float _sledY;
        private float _stumpStartY;
        private float _spawnDelay;
        private int _selectedLane;
        private int _stumpLane;
        private int _nextObstacleIndex;
        private int _dodges;
        private bool _stumpPassed;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _sledY = _sled.anchoredPosition.y;
            _stumpStartY = _stump.anchoredPosition.y;
            for (int index = 0; index < _laneActions.Length; index++)
            {
                int lane = index;
                _laneActions[index] = () => SelectLane(lane);
            }
        }

        private void OnEnable()
        {
            for (int lane = 0; lane < _laneActions.Length; lane++)
                _laneButtons[lane].onClick.AddListener(_laneActions[lane]);

            _restartButton.onClick.AddListener(StartRound);
            ResetBoard();
            _state = RideState.Ready;
            _statusLabel.text = "点击车道按钮换道";
            _restartLabel.text = "开始";
            SetLaneInput(false);
        }

        private void OnDisable()
        {
            for (int lane = 0; lane < _laneActions.Length; lane++)
                _laneButtons[lane].onClick.RemoveListener(_laneActions[lane]);

            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void Update()
        {
            if (_window.IsFrontmost)
                AdvanceRound(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }

        private void ResetBoard()
        {
            _nextObstacleIndex = 0;
            _dodges = 0;
            _spawnDelay = 0f;
            _stumpPassed = false;
            _stump.gameObject.SetActive(false);
            MoveSled(CenterLane);
            ShowCount();
        }

        private void StartRound()
        {
            ResetBoard();
            _state = RideState.Sliding;
            _statusLabel.text = "避开前方树桩";
            _restartLabel.text = "重开";
            SetLaneInput(true);
            SpawnNextObstacle();
        }

        private void SelectLane(int lane)
        {
            if (_state == RideState.Sliding && _window.IsFrontmost)
                MoveSled(lane);
        }

        private void MoveSled(int lane)
        {
            _selectedLane = lane;
            _sled.anchoredPosition = new Vector2(LanePositions[lane], _sledY);
            for (int index = 0; index < _laneHighlights.Length; index++)
            {
                Color tint = _laneHighlights[index].color;
                tint.a = index == lane ? HighlightAlpha : 0f;
                _laneHighlights[index].color = tint;
            }
        }

        private void AdvanceRound(float deltaTime)
        {
            if (_state != RideState.Sliding)
                return;

            if (!_stump.gameObject.activeSelf)
            {
                _spawnDelay -= deltaTime;
                if (_spawnDelay <= 0f)
                    SpawnNextObstacle();

                return;
            }

            Vector2 position = _stump.anchoredPosition;
            float previousY = position.y;
            position.y -= StumpSpeed * deltaTime;
            _stump.anchoredPosition = position;

            if (!_stumpPassed && previousY > _sledY && position.y <= _sledY)
            {
                if (_stumpLane == _selectedLane)
                {
                    FinishRound(RideState.Lost, "撞到树桩了");
                    return;
                }

                _stumpPassed = true;
                _dodges++;
                ShowCount();
                if (_dodges == ObstacleLanes.Length)
                {
                    FinishRound(RideState.Won, "成功避开 8 个树桩！");
                    return;
                }
            }

            if (position.y <= EndOfLane)
            {
                _stump.gameObject.SetActive(false);
                _spawnDelay = SpawnGap;
            }
        }

        private void SpawnNextObstacle()
        {
            _stumpLane = ObstacleLanes[_nextObstacleIndex++];
            _stump.anchoredPosition = new Vector2(LanePositions[_stumpLane], _stumpStartY);
            _stumpPassed = false;
            _stump.gameObject.SetActive(true);
        }

        private void ShowCount() => _countLabel.SetText("避开 {0} / {1}", _dodges, ObstacleLanes.Length);

        private void SetLaneInput(bool enabled)
        {
            foreach (Button button in _laneButtons)
                button.interactable = enabled;
        }

        private void FinishRound(RideState state, string message)
        {
            _state = state;
            _statusLabel.text = message;
            _restartLabel.text = "再玩一次";
            SetLaneInput(false);
        }
    }
}
