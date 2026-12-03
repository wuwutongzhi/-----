using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.LilyHop
{
    public sealed class LilyHopGame : MonoBehaviour
    {
        private const float MinDistance = 65f;
        private const float MaxDistance = 300f;
        private const float LandingTolerance = 25f;
        private const float ChargeSeconds = 0.85f;
        private const float JumpSeconds = 0.52f;
        private const float JumpHeight = 70f;
        private const float SettleSeconds = 0.22f;
        private const string Prompt = "按住蓄力区，松开起跳";

        private static readonly float[] TargetDistances = { 140f, 198f, 110f, 230f, 172f };

        private enum JumpState
        {
            Ready,
            Charging,
            Jumping,
            Settling,
            Won,
            Lost
        }

        [SerializeField] private RectTransform _frog;
        [SerializeField] private RectTransform _nearPad;
        [SerializeField] private RectTransform _farPad;
        [SerializeField] private RectTransform _chargeArea;
        [SerializeField] private RectTransform _chargeFill;
        [SerializeField] private RectTransform _goalBand;
        [SerializeField] private TMP_Text _jumpLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private MiniGameWindow _window;
        private Canvas _canvas;
        private float _frogStandY;
        private float _farPadY;
        private JumpState _state;
        private int _jumps;
        private float _charge;
        private float _jumpElapsed;
        private float _settleRemaining;
        private Vector2 _jumpOrigin;
        private Vector2 _jumpTarget;
        private bool _jumpLands;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _frogStandY = _frog.anchoredPosition.y;
            _farPadY = _farPad.anchoredPosition.y;
        }

        private void OnEnable()
        {
            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable() => _restartButton.onClick.RemoveListener(StartRound);

        private void Update()
        {
            if (!_window.IsFrontmost)
            {
                if (_state == JumpState.Charging)
                    PrepareJump();

                return;
            }

            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var mouse = Mouse.current;
            switch (_state)
            {
                case JumpState.Ready:
                    if (mouse?.leftButton.wasPressedThisFrame == true && PointerOverChargeArea(mouse))
                        BeginCharge();
                    break;
                case JumpState.Charging:
                    if (mouse == null)
                        PrepareJump();
                    else if (mouse.leftButton.isPressed)
                        AdvanceCharge(deltaTime);
                    else
                        BeginJump();
                    break;
                case JumpState.Jumping:
                    AdvanceJump(deltaTime);
                    break;
                case JumpState.Settling:
                    AdvanceSettling(deltaTime);
                    break;
            }
        }

        private bool PointerOverChargeArea(Mouse mouse)
        {
            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(_chargeArea, mouse.position.ReadValue(), camera);
        }

        private void StartRound()
        {
            _jumps = 0;
            ShowJumpCount();
            PrepareJump();
        }

        private void PrepareJump()
        {
            float nearX = _nearPad.anchoredPosition.x;
            float distance = TargetDistances[_jumps];
            _frog.anchoredPosition = new Vector2(nearX, _frogStandY);
            _farPad.anchoredPosition = new Vector2(nearX + distance, _farPadY);

            _charge = 0f;
            SetGaugeRange(_chargeFill, 0f, 0f);
            SetGaugeRange(_goalBand,
                Mathf.InverseLerp(MinDistance, MaxDistance, distance - LandingTolerance),
                Mathf.InverseLerp(MinDistance, MaxDistance, distance + LandingTolerance));
            _state = JumpState.Ready;
            _statusLabel.text = Prompt;
        }

        private void BeginCharge()
        {
            _state = JumpState.Charging;
            _statusLabel.text = "松开起跳";
        }

        private void AdvanceCharge(float deltaTime)
        {
            _charge = Mathf.Clamp01(_charge + deltaTime / ChargeSeconds);
            SetGaugeRange(_chargeFill, 0f, _charge);
        }

        private void BeginJump()
        {
            float distance = Mathf.Lerp(MinDistance, MaxDistance, _charge);
            _jumpLands = Mathf.Abs(distance - TargetDistances[_jumps]) <= LandingTolerance;
            _jumpOrigin = _frog.anchoredPosition;
            _jumpTarget = new Vector2(_jumpOrigin.x + distance, _frogStandY - (_jumpLands ? 0f : 28f));
            _jumpElapsed = 0f;
            _state = JumpState.Jumping;
            _statusLabel.text = "起跳！";
        }

        private void AdvanceJump(float deltaTime)
        {
            _jumpElapsed += deltaTime;
            float progress = Mathf.Clamp01(_jumpElapsed / JumpSeconds);
            Vector2 position = Vector2.Lerp(_jumpOrigin, _jumpTarget, progress);
            position.y += 4f * JumpHeight * progress * (1f - progress);
            _frog.anchoredPosition = position;

            if (progress < 1f)
                return;

            if (!_jumpLands)
            {
                _state = JumpState.Lost;
                _statusLabel.text = "掉进水里了";
                return;
            }

            _jumps++;
            ShowJumpCount();
            if (_jumps == TargetDistances.Length)
            {
                _state = JumpState.Won;
                _statusLabel.text = "连跳 5 片荷叶！";
                return;
            }

            _settleRemaining = SettleSeconds;
            _state = JumpState.Settling;
            _statusLabel.text = "跳到了！";
        }

        private void AdvanceSettling(float deltaTime)
        {
            _settleRemaining -= deltaTime;
            if (_settleRemaining <= 0f)
                PrepareJump();
        }

        private void ShowJumpCount() => _jumpLabel.SetText("跳跃 {0} / {1}", _jumps, TargetDistances.Length);

        private static void SetGaugeRange(RectTransform graphic, float min, float max)
        {
            graphic.anchorMin = new Vector2(min, graphic.anchorMin.y);
            graphic.anchorMax = new Vector2(max, graphic.anchorMax.y);
            graphic.offsetMin = new Vector2(0f, graphic.offsetMin.y);
            graphic.offsetMax = new Vector2(0f, graphic.offsetMax.y);
        }
    }
}
