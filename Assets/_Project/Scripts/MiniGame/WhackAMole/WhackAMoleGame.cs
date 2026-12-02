using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.WhackAMole
{
    public sealed class WhackAMoleGame : MonoBehaviour
    {
        private const int RoundSeconds = 15;
        private const double TargetInterval = 0.85;

        [SerializeField] private Button[] _cells;
        [SerializeField] private GameObject[] _targets;
        [SerializeField] private TMP_Text _scoreText;
        [SerializeField] private TMP_Text _timeText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Color _targetColor = new Color32(120, 76, 57, 255);

        private int _score;
        private int _displayedSeconds = -1;
        private int _targetIndex = -1;
        private Color _normalCellColor;
        private double _roundEndsAt;
        private double _targetMovesAt;
        private bool _roundIsRunning;

        private void Awake()
        {
            for (int index = 0; index < _cells.Length; index++)
            {
                int cellIndex = index;
                _cells[index].onClick.AddListener(() => HitCell(cellIndex));
            }

            _restartButton.onClick.AddListener(StartRound);
        }

        private void OnEnable() => StartRound();

        private void OnDisable()
        {
            _roundIsRunning = false;
            ClearTarget();
        }

        private void Update()
        {
            if (!_roundIsRunning)
                return;

            double now = Time.unscaledTimeAsDouble;
            if (now >= _roundEndsAt)
            {
                FinishRound();
                return;
            }

            ShowTime(Mathf.CeilToInt((float)(_roundEndsAt - now)));
            if (now >= _targetMovesAt)
                MoveTarget(now);
        }

        private void StartRound()
        {
            double now = Time.unscaledTimeAsDouble;
            _roundEndsAt = now + RoundSeconds;
            _roundIsRunning = true;
            _score = 0;
            _scoreText.SetText("得分 {0}", _score);
            ShowTime(RoundSeconds);
            _statusText.text = "点击亮起的格子";
            ShowTarget(Random.Range(0, _cells.Length), now);
        }

        private void FinishRound()
        {
            _roundIsRunning = false;
            ClearTarget();
            ShowTime(0);
            _statusText.text = "时间到！";
        }

        private void HitCell(int cellIndex)
        {
            if (!_roundIsRunning || cellIndex != _targetIndex)
                return;

            double now = Time.unscaledTimeAsDouble;
            if (now >= _roundEndsAt)
            {
                FinishRound();
                return;
            }

            _score++;
            _scoreText.SetText("得分 {0}", _score);
            MoveTarget(now);
        }

        private void MoveTarget(double now)
        {
            int nextIndex = Random.Range(0, _cells.Length - 1);
            if (nextIndex >= _targetIndex)
                nextIndex++;

            ShowTarget(nextIndex, now);
        }

        private void ShowTarget(int cellIndex, double now)
        {
            ClearTarget();
            _targetIndex = cellIndex;
            Graphic cellGraphic = _cells[cellIndex].targetGraphic;
            _normalCellColor = cellGraphic.color;
            cellGraphic.color = _targetColor;
            _targets[cellIndex].SetActive(true);
            _targetMovesAt = now + TargetInterval;
        }

        private void ClearTarget()
        {
            if (_targetIndex < 0)
                return;

            _cells[_targetIndex].targetGraphic.color = _normalCellColor;
            _targets[_targetIndex].SetActive(false);
            _targetIndex = -1;
        }

        private void ShowTime(int seconds)
        {
            if (_displayedSeconds == seconds)
                return;

            _displayedSeconds = seconds;
            _timeText.SetText("剩余 {0} 秒", seconds);
        }
    }
}
