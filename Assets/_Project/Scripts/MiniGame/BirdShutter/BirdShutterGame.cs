using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.BirdShutter
{
    public sealed class BirdShutterGame : MonoBehaviour
    {
        private const int TargetShots = 5;
        private const int MaxMisses = 3;
        private const float FlightSpeed = 220f;
        private const float FlashSeconds = 0.25f;
        private const string Prompt = "鸟进取景框时按快门";

        private static readonly Color HitTint = new Color32(127, 234, 199, 130);
        private static readonly Color MissTint = new Color32(255, 132, 128, 115);

        [SerializeField] private RectTransform _flightArea;
        [SerializeField] private RectTransform _subject;
        [SerializeField] private RectTransform _captureZone;
        [SerializeField] private TMP_Text _shotsLabel;
        [SerializeField] private TMP_Text _missesLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _shutterButton;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Image _feedback;

        private MiniGameWindow _window;
        private Vector3 _subjectScale;
        private float _subjectStartY;
        private float _subjectX;
        private float _flightPhase;
        private int _direction;
        private int _shots;
        private int _misses;
        private bool _roundIsRunning;
        private bool _capturedThisPass;
        private float _feedbackRemaining;
        private Color _feedbackTint;

        private float TravelLimit => (_flightArea.rect.width - _subject.rect.width) * 0.5f;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _subjectScale = _subject.localScale;
            _subjectStartY = _subject.anchoredPosition.y;
        }

        private void OnEnable()
        {
            _shutterButton.onClick.AddListener(TakePhoto);
            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            _shutterButton.onClick.RemoveListener(TakePhoto);
            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void Update()
        {
            if (!_window.IsFrontmost)
                return;

            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            FadeFeedback(deltaTime);
            if (_roundIsRunning)
                AdvanceFlight(deltaTime);
        }

        private void StartRound()
        {
            _shots = 0;
            _misses = 0;
            _subjectX = -TravelLimit;
            _flightPhase = 0f;
            _capturedThisPass = false;
            _feedbackRemaining = 0f;
            _feedback.color = Color.clear;
            _roundIsRunning = true;
            _shutterButton.interactable = true;
            _shotsLabel.SetText("照片 {0} / {1}", _shots, TargetShots);
            _missesLabel.SetText("失误 {0} / {1}", _misses, MaxMisses);
            _statusLabel.text = Prompt;
            FaceDirection(1);
            DrawSubject();
        }

        private void AdvanceFlight(float deltaTime)
        {
            _subjectX += FlightSpeed * _direction * deltaTime;
            float limit = TravelLimit;
            if (Mathf.Abs(_subjectX) > limit)
            {
                float edge = limit * _direction;
                _subjectX = edge + (edge - _subjectX);
                _capturedThisPass = false;
                FaceDirection(-_direction);
            }

            _flightPhase = Mathf.Repeat(_flightPhase + 6f * deltaTime, 2f * Mathf.PI);
            DrawSubject();
        }

        private void FaceDirection(int direction)
        {
            _direction = direction;
            _subject.localScale = new Vector3(_subjectScale.x * direction, _subjectScale.y, _subjectScale.z);
        }

        private void DrawSubject()
        {
            _subject.anchoredPosition = new Vector2(_subjectX, _subjectStartY + 6f * Mathf.Sin(_flightPhase));
        }

        private bool IsFramed()
        {
            Vector2 offset = _subject.anchoredPosition - _captureZone.anchoredPosition;
            Rect frame = _captureZone.rect;
            return Mathf.Abs(offset.x) <= frame.width * 0.5f && Mathf.Abs(offset.y) <= frame.height * 0.5f;
        }

        private void TakePhoto()
        {
            if (!_window.IsFrontmost || !_roundIsRunning)
                return;

            if (IsFramed())
            {
                if (_capturedThisPass)
                    return;

                _capturedThisPass = true;
                _shotsLabel.SetText("照片 {0} / {1}", ++_shots, TargetShots);
                Flash(HitTint, "拍到了！");
                if (_shots == TargetShots)
                    FinishRound("拍满 5 张了！");
            }
            else
            {
                _missesLabel.SetText("失误 {0} / {1}", ++_misses, MaxMisses);
                Flash(MissTint, "没拍到");
                if (_misses == MaxMisses)
                    FinishRound("错过 3 次，结束");
            }
        }

        private void Flash(Color tint, string message)
        {
            _feedbackTint = tint;
            _feedback.color = tint;
            _feedbackRemaining = FlashSeconds;
            _statusLabel.text = message;
        }

        private void FadeFeedback(float deltaTime)
        {
            if (_feedbackRemaining <= 0f)
                return;

            _feedbackRemaining = Mathf.Max(0f, _feedbackRemaining - deltaTime);
            Color tint = _feedbackTint;
            tint.a *= _feedbackRemaining / FlashSeconds;
            _feedback.color = tint;
            if (_feedbackRemaining == 0f && _roundIsRunning)
                _statusLabel.text = Prompt;
        }

        private void FinishRound(string message)
        {
            _roundIsRunning = false;
            _shutterButton.interactable = false;
            _statusLabel.text = message;
        }
    }
}
