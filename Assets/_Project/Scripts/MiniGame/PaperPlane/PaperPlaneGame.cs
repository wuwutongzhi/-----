using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MiniGames.PaperPlane
{
    public sealed class PaperPlaneGame : MonoBehaviour, IPointerDownHandler
    {
        private const float Lift = 210f;
        private const float Gravity = 590f;
        private const float GateSpacing = 238f;
        private const float PlaneHalfWidth = 16f;
        private const float PlaneHalfHeight = 9f;

        private enum FlightState
        {
            Ready,
            Flying,
            Crashed
        }

        [SerializeField] private RectTransform _playfield;
        [SerializeField] private RectTransform _plane;
        [SerializeField] private PaperPlaneGate _gatePrefab;
        [SerializeField] private RectTransform _gateLayer;
        [SerializeField] private TMP_Text _scoreText;
        [SerializeField] private GameObject _messagePanel;
        [SerializeField] private TMP_Text _messageText;

        private readonly List<PaperPlaneGate> _gates = new();
        private MiniGameWindow _window;
        private Vector2 _launchPosition;
        private FlightState _state;
        private float _verticalSpeed;
        private float _lastGapCenter;
        private int _score;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _launchPosition = _plane.anchoredPosition;
            _scoreText.SetText("得分 {0}", 0);
            ShowMessage("点击或按空格起飞");
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && _window.IsFrontmost)
                HandleFlightInput();
        }

        private void Update()
        {
            if (!_window.IsFrontmost)
                return;

            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true)
                HandleFlightInput();

            if (_state == FlightState.Flying)
                AdvanceFlight(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
        }

        private void HandleFlightInput()
        {
            if (_state != FlightState.Flying)
                BeginFlight();

            _verticalSpeed = Lift;
        }

        private void BeginFlight()
        {
            foreach (var gate in _gates)
                Destroy(gate.gameObject);

            _gates.Clear();
            _score = 0;
            _scoreText.SetText("得分 {0}", _score);
            _plane.anchoredPosition = _launchPosition;
            _plane.localRotation = Quaternion.identity;
            _state = FlightState.Flying;
            _messagePanel.SetActive(false);

            Rect field = _playfield.rect;
            _lastGapCenter = field.center.y;
            AddGate(field.xMax - 70f, _lastGapCenter, field);
        }

        private void AdvanceFlight(float deltaTime)
        {
            Rect field = _playfield.rect;
            _verticalSpeed -= Gravity * deltaTime;
            Vector2 planePosition = _plane.anchoredPosition;
            planePosition.y += _verticalSpeed * deltaTime;
            _plane.anchoredPosition = planePosition;
            float tilt = Mathf.Clamp(_verticalSpeed * 0.11f, -38f, 21f);
            _plane.localRotation = Quaternion.Euler(0f, 0f, tilt);

            Rect plane = Rect.MinMaxRect(
                planePosition.x - PlaneHalfWidth, planePosition.y - PlaneHalfHeight,
                planePosition.x + PlaneHalfWidth, planePosition.y + PlaneHalfHeight);
            if (plane.yMin < field.yMin || plane.yMax > field.yMax)
            {
                Crash();
                return;
            }

            float distance = (174f + 4f * Mathf.Min(_score, 16)) * deltaTime;
            for (int index = _gates.Count - 1; index >= 0; index--)
            {
                var gate = _gates[index];
                gate.Scroll(distance);
                if (gate.Blocks(plane))
                {
                    Crash();
                    return;
                }

                if (gate.TryPass(plane.xMin))
                    _scoreText.SetText("得分 {0}", ++_score);

                if (gate.Right < field.xMin)
                {
                    Destroy(gate.gameObject);
                    _gates.RemoveAt(index);
                }
            }

            float spawnX = field.xMax + _gatePrefab.HalfWidth;
            if (_gates[^1].X <= spawnX - GateSpacing)
            {
                float gapTravel = field.height * 0.20f;
                _lastGapCenter = Mathf.Clamp(_lastGapCenter + Random.Range(-60f, 60f),
                    field.center.y - gapTravel, field.center.y + gapTravel);
                AddGate(spawnX, _lastGapCenter, field);
            }
        }

        private void AddGate(float x, float gapCenter, Rect field)
        {
            float gapHeight = 156f - 2f * Mathf.Min(_score, 13);
            var gate = Instantiate(_gatePrefab, _gateLayer, false);
            gate.Configure(x, gapCenter, gapHeight, field);
            _gates.Add(gate);
        }

        private void Crash()
        {
            _state = FlightState.Crashed;
            ShowMessage("飞行结束\n点击或按空格重开");
        }

        private void ShowMessage(string text)
        {
            _messageText.text = text;
            _messagePanel.SetActive(true);
        }
    }
}
