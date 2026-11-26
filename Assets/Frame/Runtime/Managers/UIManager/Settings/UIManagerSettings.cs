using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    [CreateAssetMenu(fileName = "UIManagerSettings", menuName = "DarkNaku/UIManagerSettings")]
    public sealed class UIManagerSettings : ScriptableObject
    {
        [SerializeField] private UIRoot _rootPrefab;
        [SerializeField] private Vector2 _referenceResolution = new Vector2(1920f, 1080f);
        [SerializeField] private RenderMode _renderMode = RenderMode.ScreenSpaceOverlay;
        [SerializeField] private bool _persistAcrossScenes;
        [SerializeField, Min(0)] private int _maxOpenWindows;

        public UIRoot RootPrefab => _rootPrefab;
        // 未配置根 Prefab 时用于创建默认 Canvas。
        public Vector2 ReferenceResolution => _referenceResolution;
        public RenderMode RenderMode => _renderMode;
        public bool PersistAcrossScenes => _persistAcrossScenes;
        public int MaxOpenWindows => _maxOpenWindows;
    }
}
