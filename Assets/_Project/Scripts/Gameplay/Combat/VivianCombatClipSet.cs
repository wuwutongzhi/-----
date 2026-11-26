using UnityEngine;

namespace DesktopGame
{
    /// <summary>
    /// Data-driven Animancer clip configuration for Vivian's combat gameplay scene.
    /// </summary>
    [CreateAssetMenu(fileName = "VivianCombatClipSet", menuName = "DesktopGame/Vivian Combat Clip Set")]
    public sealed class VivianCombatClipSet : ScriptableObject
    {
        [Header("Locomotion")]
        public AnimationClip IdleLoop;
        public AnimationClip WalkStart;
        public AnimationClip WalkLoop;
        public AnimationClip WalkEnd;
        public AnimationClip RunLoop;
        public AnimationClip RunEnd;
        public AnimationClip TurnBack;

        [Header("Evade & Rush")]
        public AnimationClip EvadeFront;
        public AnimationClip EvadeBack;
        public AnimationClip AttackRush;
        public AnimationClip AttackRushEnd;

        [Header("4-Hit Normal Combo & Recoveries")]
        public AnimationClip[] AttackNormal = new AnimationClip[4];
        public AnimationClip[] AttackNormalEnd = new AnimationClip[4];

        [Header("Ex Special (E)")]
        public AnimationClip AttackExSpecial;
        public AnimationClip AttackExSpecialEnd;

        [Header("Ultimate Cutscene (R)")]
        public AnimationClip UltimateStart;
        public AnimationClip UltimateMain;
        public AnimationClip UltimateEnd;

        [Header("Facial Layer (Layer 1)")]
        public AnimationClip FacialIdle;
        public AnimationClip FacialFocus;
        public AnimationClip FacialSpecial;
        public AnimationClip FacialHappy;
    }
}
