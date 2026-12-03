using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.RadioEcho
{
    public sealed class RadioEchoGame : MonoBehaviour
    {
        private const int StartingLength = 3;
        private const int RoundCount = 5;
        private const float PlaybackLeadIn = 0.30f;
        private const float PlaybackFlash = 0.48f;
        private const float PlaybackGap = 0.20f;
        private const float InputFlash = 0.16f;

        private enum EchoState
        {
            Ready,
            Playback,
            Input,
            Won,
            Lost
        }

        [SerializeField] private Button[] _pads;
        [SerializeField] private Button _startButton;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _progressText;
        [SerializeField] private TMP_Text _statusText;

        private readonly List<int> _sequence = new(StartingLength + RoundCount - 1);
        private MiniGameWindow _window;
        private TMP_Text _startLabel;
        private Color[] _padColors;
        private EchoState _state;
        private int _round = 1;
        private int _inputIndex;
        private int _playbackIndex;
        private int _litPad = -1;
        private float _timeRemaining;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _startLabel = _startButton.GetComponentInChildren<TMP_Text>(true);
            _startButton.onClick.AddListener(StartGame);
            _padColors = new Color[_pads.Length];
            for (int index = 0; index < _pads.Length; index++)
            {
                int pad = index;
                _padColors[pad] = _pads[pad].targetGraphic.color;
                _pads[pad].onClick.AddListener(() => PressPad(pad));
            }

            SetPadInput(false);
            SetLitPad(-1);
            _startButton.interactable = true;
            _startLabel.SetText("开始");
            _statusText.SetText("点击开始，记住通道亮起的顺序。");
            UpdateCounters();
        }

        private void Update()
        {
            if (!_window.IsFrontmost || (_state != EchoState.Playback && _litPad < 0))
                return;

            _timeRemaining -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_timeRemaining > 0f)
                return;

            if (_state == EchoState.Playback)
                AdvancePlayback();
            else
                FinishInputFlash();
        }

        private void StartGame()
        {
            if (!_window.IsFrontmost || _state is EchoState.Playback or EchoState.Input)
                return;

            _round = 1;
            _sequence.Clear();
            for (int index = 0; index < StartingLength; index++)
                _sequence.Add(Random.Range(0, _pads.Length));

            _startButton.interactable = false;
            _startLabel.SetText("进行中");
            BeginPlayback();
        }

        private void BeginPlayback()
        {
            _state = EchoState.Playback;
            _playbackIndex = 0;
            _inputIndex = 0;
            _timeRemaining = PlaybackLeadIn;
            SetPadInput(false);
            SetLitPad(-1);
            _statusText.SetText("记住通道亮起的顺序。");
            UpdateCounters();
        }

        private void AdvancePlayback()
        {
            if (_litPad >= 0)
            {
                SetLitPad(-1);
                _timeRemaining = PlaybackGap;
                return;
            }

            if (_playbackIndex == _sequence.Count)
            {
                _state = EchoState.Input;
                SetPadInput(true);
                _statusText.SetText("按刚才的顺序点击通道。");
                return;
            }

            SetLitPad(_sequence[_playbackIndex++]);
            _timeRemaining = PlaybackFlash;
        }

        private void PressPad(int pad)
        {
            if (!_window.IsFrontmost || _state != EchoState.Input || _inputIndex >= _sequence.Count)
                return;

            if (_sequence[_inputIndex] != pad)
            {
                FinishGame(false);
                return;
            }

            _inputIndex++;
            SetLitPad(pad);
            _timeRemaining = InputFlash;
            UpdateCounters();
            if (_inputIndex == _sequence.Count)
                SetPadInput(false);
        }

        private void FinishInputFlash()
        {
            SetLitPad(-1);
            if (_inputIndex != _sequence.Count)
                return;

            if (_round == RoundCount)
            {
                FinishGame(true);
                return;
            }

            _round++;
            _sequence.Add(Random.Range(0, _pads.Length));
            BeginPlayback();
        }

        private void FinishGame(bool won)
        {
            _state = won ? EchoState.Won : EchoState.Lost;
            _timeRemaining = 0f;
            SetLitPad(-1);
            SetPadInput(false);
            _startButton.interactable = true;
            _startLabel.SetText("再来一局");
            _statusText.SetText(won ? "全部接收成功！" : "顺序不对。点击再来一局。");
        }

        private void SetPadInput(bool enabled)
        {
            foreach (var pad in _pads)
                pad.interactable = enabled;
        }

        private void SetLitPad(int litPad)
        {
            _litPad = litPad;
            for (int index = 0; index < _pads.Length; index++)
            {
                Color original = _padColors[index];
                Color color = index == litPad ? Color.Lerp(original, Color.white, 0.35f) : original * 0.64f;
                color.a = original.a;
                _pads[index].targetGraphic.color = color;
            }
        }

        private void UpdateCounters()
        {
            int length = _sequence.Count == 0 ? StartingLength : _sequence.Count;
            _roundText.SetText("轮次 {0} / {1}", _round, RoundCount);
            _progressText.SetText("进度 {0} / {1}", _inputIndex, length);
        }
    }
}
