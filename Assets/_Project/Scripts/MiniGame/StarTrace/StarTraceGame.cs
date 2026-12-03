using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.StarTrace
{
    public sealed class StarTraceGame : MonoBehaviour
    {
        private const string Prompt = "按住 1 号星，依次连接";

        private static readonly Color32 NextStarColor = new Color32(246, 200, 121, 255);
        private static readonly Color32 ConnectedStarColor = new Color32(112, 221, 223, 255);

        [SerializeField] private RectTransform _playfield;
        [SerializeField] private RectTransform[] _stars;
        [SerializeField] private Image[] _links;
        [SerializeField] private RectTransform _trail;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private MiniGameWindow _window;
        private Canvas _canvas;
        private Image[] _starImages;
        private Color[] _starIdleColors;
        private int _connectedCount;
        private bool _dragging;
        private bool _won;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _starImages = new Image[_stars.Length];
            _starIdleColors = new Color[_stars.Length];
            for (int index = 0; index < _stars.Length; index++)
            {
                var image = _stars[index].GetComponent<Image>();
                _starImages[index] = image;
                _starIdleColors[index] = image.color;
            }
        }

        private void OnEnable()
        {
            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable() => _restartButton.onClick.RemoveListener(StartRound);

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && _dragging)
                ResetAttempt(Prompt);
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (!_window.IsFrontmost || mouse == null)
            {
                if (_dragging)
                    ResetAttempt(Prompt);

                return;
            }

            if (_won)
                return;

            Vector2 screenPoint = mouse.position.ReadValue();
            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (_dragging)
            {
                ContinueTrace(screenPoint, camera, mouse.leftButton.isPressed);
            }
            else if (mouse.leftButton.wasPressedThisFrame &&
                RectTransformUtility.RectangleContainsScreenPoint(_stars[0], screenPoint, camera))
            {
                _dragging = true;
                AcceptStar();
            }
        }

        private void ContinueTrace(Vector2 screenPoint, Camera camera, bool buttonHeld)
        {
            for (int index = _connectedCount; index < _stars.Length; index++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(_stars[index], screenPoint, camera))
                    continue;

                if (index == _connectedCount)
                    AcceptStar();
                else
                    ResetAttempt("顺序错了，从 1 号重新开始");
                break;
            }

            if (!_dragging)
                return;

            if (buttonHeld)
                DrawTrail(screenPoint, camera);
            else
                ResetAttempt("松开了，从 1 号重新开始");
        }

        private void AcceptStar()
        {
            _connectedCount++;
            RefreshTrace();
            if (_connectedCount == _stars.Length)
            {
                _won = true;
                _dragging = false;
                _trail.gameObject.SetActive(false);
                _statusLabel.text = "八颗星都连上了！";
                return;
            }

            _statusLabel.SetText("下一颗是 {0} 号星", _connectedCount + 1);
        }

        private void DrawTrail(Vector2 screenPoint, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_playfield, screenPoint, camera, out Vector2 point))
            {
                _trail.gameObject.SetActive(false);
                return;
            }

            Rect bounds = _playfield.rect;
            point.x = Mathf.Clamp(point.x, bounds.xMin, bounds.xMax);
            point.y = Mathf.Clamp(point.y, bounds.yMin, bounds.yMax);

            Vector2 origin = _stars[_connectedCount - 1].anchoredPosition;
            Vector2 delta = point - origin;
            float width = delta.magnitude;
            _trail.anchoredPosition = (origin + point) * 0.5f;
            _trail.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _trail.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            _trail.gameObject.SetActive(width >= 1f);
        }

        private void StartRound()
        {
            _won = false;
            ResetAttempt(Prompt);
        }

        private void ResetAttempt(string message)
        {
            _connectedCount = 0;
            _dragging = false;
            _trail.gameObject.SetActive(false);
            RefreshTrace();
            _statusLabel.text = message;
        }

        private void RefreshTrace()
        {
            for (int index = 0; index < _stars.Length; index++)
            {
                Color color = _starIdleColors[index];
                if (index < _connectedCount)
                    color = ConnectedStarColor;
                else if (index == _connectedCount)
                    color = NextStarColor;
                _starImages[index].color = color;
            }

            for (int index = 0; index < _links.Length; index++)
                _links[index].gameObject.SetActive(index + 1 < _connectedCount);

            _countLabel.SetText("已连 {0} / {1}", _connectedCount, _stars.Length);
        }
    }
}
