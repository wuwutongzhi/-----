using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.ColorLab
{
    public sealed class ColorLabGame : MonoBehaviour
    {
        private const int ChannelCount = 3;
        private const int MaximumLevel = 5;
        private const int InitialLevel = 2;
        private static readonly string[] ChannelNames = { "红", "绿", "蓝" };
        private static readonly int[][] Targets =
        {
            new[] { 4, 2, 2 },
            new[] { 1, 4, 3 },
            new[] { 3, 0, 5 }
        };

        [SerializeField] private Image _targetSwatch;
        [SerializeField] private Image _mixSwatch;
        [SerializeField] private Button[] _minusButtons;
        [SerializeField] private Button[] _plusButtons;
        [SerializeField] private TMP_Text[] _channelTexts;
        [SerializeField] private TMP_Text _stageText;
        [SerializeField] private TMP_Text _attemptText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _checkButton;

        private readonly int[] _mixLevels = new int[ChannelCount];
        private MiniGameWindow _window;
        private TMP_Text _checkLabel;
        private int _stageIndex;
        private int _attempts;
        private bool _matched;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _checkLabel = _checkButton.GetComponentInChildren<TMP_Text>(true);
            for (int index = 0; index < ChannelCount; index++)
            {
                int channel = index;
                _minusButtons[channel].onClick.AddListener(() => AdjustChannel(channel, -1));
                _plusButtons[channel].onClick.AddListener(() => AdjustChannel(channel, 1));
            }

            _checkButton.onClick.AddListener(CheckOrAdvance);
            LoadStage(0);
        }

        private void LoadStage(int index)
        {
            _stageIndex = index;
            _attempts = 0;
            _matched = false;
            for (int channel = 0; channel < ChannelCount; channel++)
                _mixLevels[channel] = InitialLevel;

            _targetSwatch.color = SwatchColor(Targets[index]);
            _stageText.SetText("第 {0} / {1} 张", index + 1, Targets.Length);
            _attemptText.SetText("试印 {0} 次", _attempts);
            _statusText.SetText("调节红、绿、蓝，让两张样张一致。");
            _checkLabel.SetText("试印");
            RenderMix();
        }

        private void AdjustChannel(int channel, int change)
        {
            if (_matched || !_window.IsFrontmost)
                return;

            int adjusted = _mixLevels[channel] + change;
            if (adjusted < 0 || adjusted > MaximumLevel)
                return;

            _mixLevels[channel] = adjusted;
            _statusText.SetText("调好后点击试印。");
            RenderMix();
        }

        private void CheckOrAdvance()
        {
            if (!_window.IsFrontmost)
                return;

            if (_matched)
            {
                LoadStage((_stageIndex + 1) % Targets.Length);
                return;
            }

            int[] target = Targets[_stageIndex];
            _attemptText.SetText("试印 {0} 次", ++_attempts);
            _matched = _mixLevels[0] == target[0] && _mixLevels[1] == target[1] && _mixLevels[2] == target[2];
            if (!_matched)
            {
                _statusText.SetText($"{ChannelResult(0, target[0])}，{ChannelResult(1, target[1])}，{ChannelResult(2, target[2])}。");
                return;
            }

            bool lastStage = _stageIndex == Targets.Length - 1;
            if (lastStage)
                _statusText.SetText("三张都调好了！本张试印 {0} 次。", _attempts);
            else
                _statusText.SetText("匹配成功！本张试印 {0} 次。", _attempts);

            _checkLabel.SetText(lastStage ? "再来一局" : "下一张");
            RenderMix();
        }

        private string ChannelResult(int channel, int target)
        {
            int difference = _mixLevels[channel] - target;
            return ChannelNames[channel] + (difference < 0 ? "偏少" : difference > 0 ? "偏多" : "正确");
        }

        private void RenderMix()
        {
            _mixSwatch.color = SwatchColor(_mixLevels);
            for (int channel = 0; channel < ChannelCount; channel++)
            {
                int level = _mixLevels[channel];
                _channelTexts[channel].SetText("{0}", level);
                _minusButtons[channel].interactable = !_matched && level > 0;
                _plusButtons[channel].interactable = !_matched && level < MaximumLevel;
            }
        }

        private static Color SwatchColor(int[] levels) => new(
            ChannelIntensity(levels[0]), ChannelIntensity(levels[1]), ChannelIntensity(levels[2]), 1f);

        private static float ChannelIntensity(int level) => Mathf.Lerp(0.15f, 0.95f, level / (float)MaximumLevel);
    }
}
