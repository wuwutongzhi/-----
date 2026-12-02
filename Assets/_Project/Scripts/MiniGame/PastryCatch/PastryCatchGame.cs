using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.PastryCatch
{
    public sealed class PastryCatchGame : MonoBehaviour
    {
        private const int TargetScore = 8;
        private const int MaxMisses = 3;
        private const float FallSpeed = 210f;
        private const float DropGap = 0.45f;

        [SerializeField] private RectTransform _playfield;
        [SerializeField] private RectTransform _tray;
        [SerializeField] private RectTransform _pastry;
        [SerializeField] private TMP_Text _scoreLabel;
        [SerializeField] private TMP_Text _missesLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private MiniGameWindow _window;
        private Canvas _canvas;
        private Vector2 _trayStart;
        private int _score;
        private int _misses;
        private float _spawnDelay;
        private bool _roundIsRunning;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _trayStart = _tray.anchoredPosition;
        }

        private void OnEnable()
        {
            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable() => _restartButton.onClick.RemoveListener(StartRound);

        private void Update()
        {
            if (!_window.IsFrontmost || !_roundIsRunning)
                return;

            MoveTrayToMouse();
            AdvanceRound(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }

        private void StartRound()
        {
            _score = 0;
            _misses = 0;
            _spawnDelay = 0f;
            _roundIsRunning = true;
            _tray.anchoredPosition = _trayStart;
            _scoreLabel.SetText("接住 {0} / {1}", _score, TargetScore);
            _missesLabel.SetText("掉落 {0} / {1}", _misses, MaxMisses);
            _statusLabel.text = "移动鼠标接住点心";
            SpawnPastry();
        }

        private void MoveTrayToMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null)
                return;

            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_playfield, mouse.position.ReadValue(), camera, out var local))
                return;

            Rect field = _playfield.rect;
            float limit = (field.width - _tray.rect.width) * 0.5f;
            _tray.anchoredPosition = new Vector2(Mathf.Clamp(local.x - field.center.x, -limit, limit), _trayStart.y);
        }

        private void AdvanceRound(float deltaTime)
        {
            if (!_roundIsRunning)
                return;

            if (!_pastry.gameObject.activeSelf)
            {
                _spawnDelay -= deltaTime;
                if (_spawnDelay <= 0f)
                    SpawnPastry();

                return;
            }

            Vector2 position = _pastry.anchoredPosition;
            float halfHeight = _pastry.rect.height * 0.5f;
            float previousBottom = position.y - halfHeight;
            position.y -= FallSpeed * deltaTime;
            _pastry.anchoredPosition = position;

            Vector2 trayPosition = _tray.anchoredPosition;
            float trayTop = trayPosition.y + _tray.rect.height * 0.5f;
            float catchWidth = (_tray.rect.width + _pastry.rect.width) * 0.5f;
            bool crossedTray = previousBottom > trayTop && position.y - halfHeight <= trayTop;
            if (crossedTray && Mathf.Abs(position.x - trayPosition.x) < catchWidth)
                ResolveDrop(true);
            else if (position.y + halfHeight < -_playfield.rect.height * 0.5f)
                ResolveDrop(false);
        }

        private void SpawnPastry()
        {
            Rect field = _playfield.rect;
            Rect pastry = _pastry.rect;
            float limit = (field.width - pastry.width) * 0.5f;
            _pastry.anchoredPosition = new Vector2(Random.Range(-limit, limit), (field.height - pastry.height) * 0.5f);
            _pastry.gameObject.SetActive(true);
        }

        private void ResolveDrop(bool caught)
        {
            _pastry.gameObject.SetActive(false);
            _spawnDelay = DropGap;

            if (caught)
            {
                _scoreLabel.SetText("接住 {0} / {1}", ++_score, TargetScore);
                if (_score == TargetScore)
                    FinishRound("接满 8 个点心！");
            }
            else
            {
                _missesLabel.SetText("掉落 {0} / {1}", ++_misses, MaxMisses);
                if (_misses == MaxMisses)
                    FinishRound("掉落 3 个，挑战结束");
            }
        }

        private void FinishRound(string message)
        {
            _roundIsRunning = false;
            _statusLabel.text = message;
        }
    }
}
