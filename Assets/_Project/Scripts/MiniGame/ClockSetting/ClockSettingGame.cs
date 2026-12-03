using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiniGames.ClockSetting
{
    public sealed class ClockSettingGame : MonoBehaviour
    {
        private const int MinuteSlots = 12;
        private const int MinutesPerSlot = 5;
        private const int InitialMinuteOffset = 15;
        private const float ConfirmSeconds = 0.45f;

        private static readonly (int Hour, int Minute)[] Targets =
        {
            (3, 20), (8, 45), (1, 10), (10, 35), (6, 55)
        };

        private enum RoundState
        {
            Setting,
            Confirming,
            Won
        }

        [SerializeField] private Button[] _minuteButtons;
        [SerializeField] private RectTransform _minuteHand;
        [SerializeField] private RectTransform _hourHand;
        [SerializeField] private TMP_Text _targetLabel;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private readonly UnityAction[] _choiceActions = new UnityAction[MinuteSlots];
        private MiniGameWindow _window;
        private RoundState _state;
        private int _targetHour;
        private int _targetMinute;
        private int _currentMinute;
        private int _matchedCount;
        private float _confirmRemaining;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            for (int index = 0; index < MinuteSlots; index++)
            {
                int buttonIndex = index;
                _choiceActions[index] = () => SelectMinute(buttonIndex);
            }
        }

        private void OnEnable()
        {
            for (int index = 0; index < MinuteSlots; index++)
                _minuteButtons[index].onClick.AddListener(_choiceActions[index]);

            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            for (int index = 0; index < MinuteSlots; index++)
                _minuteButtons[index].onClick.RemoveListener(_choiceActions[index]);

            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void Update()
        {
            if (_window.IsFrontmost)
                AdvanceConfirmation(Time.unscaledDeltaTime);
        }

        private void StartRound()
        {
            _matchedCount = 0;
            ShowCount();
            ShowTarget();
        }

        private void ShowTarget()
        {
            (_targetHour, _targetMinute) = Targets[_matchedCount];
            _confirmRemaining = 0f;
            _state = RoundState.Setting;
            _targetLabel.text = $"目标 {_targetHour:00}:{_targetMinute:00}";
            _statusLabel.text = "把分针拨到目标时间";
            SetHands((_targetMinute + InitialMinuteOffset) % 60);
            SetMinuteInput(true);
        }

        private void SelectMinute(int buttonIndex)
        {
            if (_state != RoundState.Setting || !_window.IsFrontmost)
                return;

            SetHands(buttonIndex * MinutesPerSlot);
            if (_currentMinute != _targetMinute)
            {
                _statusLabel.text = "还不对，再试一次";
                return;
            }

            _matchedCount++;
            ShowCount();
            _state = RoundState.Confirming;
            _confirmRemaining = ConfirmSeconds;
            _statusLabel.text = "校准了！";
            SetMinuteInput(false);
        }

        private void AdvanceConfirmation(float deltaTime)
        {
            if (_state != RoundState.Confirming)
                return;

            _confirmRemaining -= deltaTime;
            if (_confirmRemaining > 0f)
                return;

            if (_matchedCount == Targets.Length)
            {
                _state = RoundState.Won;
                _statusLabel.text = "五次校时都完成了！";
                return;
            }

            ShowTarget();
        }

        private void SetHands(int minute)
        {
            _currentMinute = minute;
            _minuteHand.localRotation = Quaternion.Euler(0f, 0f, -6f * minute);
            _hourHand.localRotation = Quaternion.Euler(0f, 0f, -30f * _targetHour - 0.5f * minute);
        }

        private void ShowCount() => _countLabel.SetText("已校准 {0} / {1}", _matchedCount, Targets.Length);

        private void SetMinuteInput(bool enabled)
        {
            foreach (Button button in _minuteButtons)
                button.interactable = enabled;
        }
    }
}
