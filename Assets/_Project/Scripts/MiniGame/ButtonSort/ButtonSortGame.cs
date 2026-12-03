using System;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.ButtonSort
{
    public sealed class ButtonSortGame : MonoBehaviour
    {
        private const float PlacedScale = 0.76f;
        private const string Prompt = "把纽扣拖进同色盒子";

        private static readonly int[] ChipTypes = { 1, 0, 2, 2, 1, 0, 0, 2, 1 };
        private static readonly float[] SlotOffsets = { -38f, 0f, 38f };

        [SerializeField] private RectTransform _playfield;
        [SerializeField] private RectTransform[] _chips;
        [SerializeField] private RectTransform[] _bins;
        [SerializeField] private TMP_Text _countLabel;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private Button _restartButton;

        private readonly Vector2[] _chipHomes = new Vector2[ChipTypes.Length];
        private readonly Vector3[] _chipScales = new Vector3[ChipTypes.Length];
        private readonly bool[] _placed = new bool[ChipTypes.Length];
        private readonly int[] _binCounts = new int[3];
        private MiniGameWindow _window;
        private Canvas _canvas;
        private int _placedCount;
        private int _dragIndex = -1;
        private Vector2 _grabOffset;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            for (int index = 0; index < _chips.Length; index++)
            {
                _chipHomes[index] = _chips[index].anchoredPosition;
                _chipScales[index] = _chips[index].localScale;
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
            if (!hasFocus)
                CancelDrag();
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (!_window.IsFrontmost || mouse == null)
            {
                CancelDrag();
                return;
            }

            if (_placedCount == ChipTypes.Length)
                return;

            Vector2 screenPoint = mouse.position.ReadValue();
            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (_dragIndex >= 0)
            {
                if (mouse.leftButton.isPressed)
                    MoveDraggedChip(screenPoint, camera);
                else
                    ReleaseChip(screenPoint, camera);
            }
            else if (mouse.leftButton.wasPressedThisFrame)
            {
                BeginDrag(screenPoint, camera);
            }
        }

        private void StartRound()
        {
            _dragIndex = -1;
            _placedCount = 0;
            Array.Clear(_placed, 0, _placed.Length);
            Array.Clear(_binCounts, 0, _binCounts.Length);
            for (int index = 0; index < _chips.Length; index++)
            {
                _chips[index].anchoredPosition = _chipHomes[index];
                _chips[index].localScale = _chipScales[index];
            }

            ShowCount();
            _statusLabel.text = Prompt;
        }

        private void BeginDrag(Vector2 screenPoint, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_playfield, screenPoint, camera, out Vector2 local))
                return;

            for (int index = _chips.Length - 1; index >= 0; index--)
            {
                var chip = _chips[index];
                if (_placed[index] || !RectTransformUtility.RectangleContainsScreenPoint(chip, screenPoint, camera))
                    continue;

                _dragIndex = index;
                _grabOffset = chip.anchoredPosition - local;
                chip.SetAsLastSibling();
                _statusLabel.text = Prompt;
                return;
            }
        }

        private void MoveDraggedChip(Vector2 screenPoint, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_playfield, screenPoint, camera, out Vector2 local))
                return;

            var chip = _chips[_dragIndex];
            Rect bounds = _playfield.rect;
            Vector2 halfSize = chip.rect.size * 0.5f;
            Vector2 position = local + _grabOffset;
            position.x = Mathf.Clamp(position.x, bounds.xMin + halfSize.x, bounds.xMax - halfSize.x);
            position.y = Mathf.Clamp(position.y, bounds.yMin + halfSize.y, bounds.yMax - halfSize.y);
            chip.anchoredPosition = position;
        }

        private void ReleaseChip(Vector2 screenPoint, Camera camera)
        {
            int chipIndex = _dragIndex;
            _dragIndex = -1;
            for (int bin = 0; bin < _bins.Length; bin++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(_bins[bin], screenPoint, camera))
                    continue;

                if (bin == ChipTypes[chipIndex])
                    PlaceChip(chipIndex, bin);
                else
                    ReturnChip(chipIndex, "颜色不对，再试试");
                return;
            }

            ReturnChip(chipIndex, Prompt);
        }

        private void PlaceChip(int chipIndex, int binIndex)
        {
            float slotOffset = SlotOffsets[_binCounts[binIndex]++];
            var chip = _chips[chipIndex];
            chip.anchoredPosition = _bins[binIndex].anchoredPosition + new Vector2(slotOffset, -4f);
            chip.localScale = _chipScales[chipIndex] * PlacedScale;
            _placed[chipIndex] = true;
            _placedCount++;
            ShowCount();
            _statusLabel.text = _placedCount == ChipTypes.Length ? "纽扣都放好了！" : "放对了！";
        }

        private void CancelDrag()
        {
            if (_dragIndex < 0)
                return;

            ReturnChip(_dragIndex, Prompt);
            _dragIndex = -1;
        }

        private void ReturnChip(int chipIndex, string message)
        {
            _chips[chipIndex].anchoredPosition = _chipHomes[chipIndex];
            _statusLabel.text = message;
        }

        private void ShowCount() => _countLabel.SetText("已放好 {0} / {1}", _placedCount, ChipTypes.Length);
    }
}
