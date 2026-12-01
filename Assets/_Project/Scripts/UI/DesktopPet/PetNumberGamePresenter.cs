using UnityEngine;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Alert")]
    public sealed class PetNumberGamePresenter : UIModalPresenter<AlertView>, IConfigurable<PetSkillOption>
    {
        private PetSkillOption _skill;
        private int _round;
        private int _points;
        private int _roundCount;
        private bool _answer;

        public void Configure(PetSkillOption skill) => _skill = skill;

        protected override void OnBeforeShow()
        {
            View.Cancel.onClick.AddListener(PickNo);
            View.Confirm.onClick.AddListener(PickYes);
            StartGame();
        }

        protected override void OnAfterHide()
        {
            View.Cancel.onClick.RemoveListener(PickNo);
            View.Confirm.onClick.RemoveListener(PickYes);
            View.SetButtonLabels(null, null);
        }

        private void StartGame()
        {
            _round = 0;
            _points = 0;
            _roundCount = Mathf.Clamp(_skill.GameRounds, 1, 10);
            PresentQuestion();
        }

        private void PresentQuestion()
        {
            int first = Random.Range(1, 20);
            int step = Random.Range(2, 9);
            _answer = Random.value < 0.5f;
            int end = first + 3 * step + (_answer ? 0 : Random.Range(1, 4));
            View.SetMessage(_skill.Label, $"第 {_round + 1} / {_roundCount} 题\n\n{first}、{first + step}、{first + 2 * step}、{end}\n\n这个数列每次增加的数字都一样吗？");
            View.SetButtonLabels("不一样", "一样");
        }

        private void PickNo() => Pick(false);
        private void PickYes() => Pick(true);

        private void Pick(bool yes)
        {
            if (_round == _roundCount)
            {
                if (yes)
                    StartGame();
                else
                    Hide();
                return;
            }

            if (yes == _answer)
                _points++;
            _round++;
            if (_round < _roundCount)
            {
                PresentQuestion();
                return;
            }
            View.SetMessage(_skill.Label, $"你答对了 {_points} / {_roundCount} 题。");
            View.SetButtonLabels("关闭", "再玩一局");
        }
    }
}
