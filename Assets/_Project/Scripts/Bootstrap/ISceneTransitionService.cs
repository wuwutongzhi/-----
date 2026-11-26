using System.Threading;
using Cysharp.Threading.Tasks;

namespace DesktopGame
{
    public readonly struct SceneTransitionProfile
    {
        public readonly string Title;
        public readonly string Subtitle;
        public readonly string TipText;
        public readonly bool ShowCombatShowcase;
        public readonly float MinimumHoldSeconds;

        public SceneTransitionProfile(
            string title,
            string subtitle,
            string tipText,
            bool showCombatShowcase,
            float minimumHoldSeconds)
        {
            Title = title;
            Subtitle = subtitle;
            TipText = tipText;
            ShowCombatShowcase = showCombatShowcase;
            MinimumHoldSeconds = minimumHoldSeconds;
        }

        public static SceneTransitionProfile ForScene(string sceneName)
        {
            if (sceneName == SceneNames.CombatGame)
            {
                return new SceneTransitionProfile(
                    title: "正在启动 · 薇薇安动作试炼",
                    subtitle: "COMBAT ARENA // INITIALIZING",
                    tipText: "操作提示：WASD 移动 · 左键四段连击 · Shift 冲刺闪避 · E 强化特殊技 · R 终结技演出 · ESC 暂停返回桌面",
                    showCombatShowcase: true,
                    minimumHoldSeconds: 0.95f);
            }

            if (sceneName == SceneNames.Desktop)
            {
                return new SceneTransitionProfile(
                    title: "正在进入桌面 · ARCTIC OS",
                    subtitle: "DESKTOP WORKSPACE // SYNCING",
                    tipText: "右键点击桌宠可呼出二级圆环菜单，支持换装、切换原生动作与自定义动作轮盘。",
                    showCombatShowcase: false,
                    minimumHoldSeconds: 0.45f);
            }

            return new SceneTransitionProfile(
                title: "正在返回主菜单",
                subtitle: "ARCTIC OS // STANDBY",
                tipText: "存档与个人配置已自动同步，可随时在主菜单读取进度。",
                showCombatShowcase: false,
                minimumHoldSeconds: 0.40f);
        }
    }

    public interface ISceneTransitionService
    {
        UniTask FadeInAsync(SceneTransitionProfile profile, CancellationToken cancellationToken = default);
        void SetProgress(float normalizedProgress);
        UniTask FadeOutAsync(CancellationToken cancellationToken = default);
    }
}
