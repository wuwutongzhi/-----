using System;
using System.Collections.Generic;
using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiniGames.RainyPostOffice
{
    public sealed class RainyPostOfficeGame : MonoBehaviour
    {
        private const int Columns = 9;
        private const int Rows = 7;
        private const float CellSize = 52f;

        [SerializeField] private RectTransform _board;
        [SerializeField] private RectTransform _floorPrefab;
        [SerializeField] private RectTransform _wallPrefab;
        [SerializeField] private RectTransform _targetPrefab;
        [SerializeField] private RectTransform _parcelPrefab;
        [SerializeField] private RectTransform _courierPrefab;
        [SerializeField] private Sprite _deliveredParcelSprite;
        [SerializeField] private TMP_Text _levelText;
        [SerializeField] private TMP_Text _movesText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField, TextArea(7, 9)] private string[] _levels;

        private readonly HashSet<Vector2Int> _walls = new();
        private readonly HashSet<Vector2Int> _targets = new();
        private readonly Dictionary<Vector2Int, Image> _parcels = new();
        private MiniGameWindow _window;
        private RectTransform _levelRoot;
        private RectTransform _courier;
        private Sprite _parcelSprite;
        private Vector2Int _courierCell;
        private int _levelIndex;
        private int _moves;
        private bool _levelComplete;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            _parcelSprite = _parcelPrefab.GetComponent<Image>().sprite;
            LoadLevel(0);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (!_window.IsFrontmost || keyboard == null || _levels == null || _levels.Length == 0)
                return;

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                int nextLevel = _levelComplete ? (_levelIndex + 1) % _levels.Length : _levelIndex;
                LoadLevel(nextLevel);
                return;
            }

            var direction = ReadDirection(keyboard);
            if (direction != Vector2Int.zero)
                TryMove(direction);
        }

        private static Vector2Int ReadDirection(Keyboard keyboard)
        {
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
                return Vector2Int.left;
            if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
                return Vector2Int.right;
            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame)
                return new Vector2Int(0, -1);
            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
                return new Vector2Int(0, 1);
            return Vector2Int.zero;
        }

        private void LoadLevel(int index)
        {
            if (_levelRoot != null)
            {
                _levelRoot.gameObject.SetActive(false);
                Destroy(_levelRoot.gameObject);
            }

            _walls.Clear();
            _targets.Clear();
            _parcels.Clear();
            _courier = null;
            _levelIndex = index;
            _levelComplete = false;
            _moves = 0;
            _movesText.SetText("步数 {0}", _moves);

            if (_levels == null || _levels.Length == 0)
            {
                _levelText.SetText("关卡");
                _statusText.SetText("尚未配置关卡");
                return;
            }

            _levelText.SetText("第 {0} / {1} 关", index + 1, _levels.Length);
            if (!TryReadLevel(_levels[index], out var rows))
            {
                _statusText.SetText("关卡地图有误");
                return;
            }

            BuildBoard(rows);
            _statusText.SetText("方向键 / WASD 移动   空格重置");
            CheckDelivery();
        }

        private static bool TryReadLevel(string layout, out string[] rows)
        {
            rows = layout?.Replace("\r", string.Empty).TrimEnd('\n').Split('\n') ?? Array.Empty<string>();
            if (rows.Length != Rows)
                return false;

            int couriers = 0;
            int parcels = 0;
            int targets = 0;
            foreach (string row in rows)
            {
                if (row.Length != Columns)
                    return false;

                foreach (char tile in row)
                {
                    if (tile is not ('#' or ' ' or '.' or '$' or '@' or '*' or '+'))
                        return false;
                    if (tile is '@' or '+')
                        couriers++;
                    if (tile is '$' or '*')
                        parcels++;
                    if (tile is '.' or '*' or '+')
                        targets++;
                }
            }

            return couriers == 1 && parcels > 0 && parcels == targets;
        }

        private void BuildBoard(string[] rows)
        {
            _levelRoot = (RectTransform)new GameObject("Level", typeof(RectTransform)).transform;
            _levelRoot.SetParent(_board, false);
            _levelRoot.anchorMin = Vector2.zero;
            _levelRoot.anchorMax = Vector2.one;
            _levelRoot.offsetMin = _levelRoot.offsetMax = Vector2.zero;

            var parcelCells = new List<Vector2Int>();
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    var cell = new Vector2Int(x, y);
                    char tile = rows[y][x];
                    PlaceTile(tile == '#' ? _wallPrefab : _floorPrefab, cell);
                    if (tile == '#')
                        _walls.Add(cell);
                    if (tile is '.' or '*' or '+')
                        _targets.Add(cell);
                    if (tile is '$' or '*')
                        parcelCells.Add(cell);
                    if (tile is '@' or '+')
                        _courierCell = cell;
                }
            }

            foreach (Vector2Int cell in _targets)
                PlaceTile(_targetPrefab, cell);

            foreach (Vector2Int cell in parcelCells)
            {
                var parcel = PlaceTile(_parcelPrefab, cell).GetComponent<Image>();
                parcel.sprite = ParcelSpriteAt(cell);
                _parcels.Add(cell, parcel);
            }

            _courier = PlaceTile(_courierPrefab, _courierCell);
        }

        private void TryMove(Vector2Int direction)
        {
            if (_courier == null || _levelComplete)
                return;

            var next = _courierCell + direction;
            if (IsBlocked(next))
                return;

            if (_parcels.TryGetValue(next, out var parcel))
            {
                var destination = next + direction;
                if (IsBlocked(destination) || _parcels.ContainsKey(destination))
                    return;

                _parcels.Remove(next);
                _parcels.Add(destination, parcel);
                parcel.rectTransform.anchoredPosition = CellPosition(destination);
                parcel.sprite = ParcelSpriteAt(destination);
            }

            _courierCell = next;
            _courier.anchoredPosition = CellPosition(next);
            _movesText.SetText("步数 {0}", ++_moves);
            CheckDelivery();
        }

        private bool IsBlocked(Vector2Int cell) =>
            cell.x < 0 || cell.x >= Columns || cell.y < 0 || cell.y >= Rows || _walls.Contains(cell);

        private void CheckDelivery()
        {
            foreach (Vector2Int cell in _parcels.Keys)
            {
                if (!_targets.Contains(cell))
                    return;
            }

            _levelComplete = true;
            _statusText.SetText(_levelIndex + 1 < _levels.Length
                ? "投递完成！按空格进入下一关"
                : "全部投递完成！按空格回到第一关");
        }

        private RectTransform PlaceTile(RectTransform prefab, Vector2Int cell)
        {
            var tile = Instantiate(prefab, _levelRoot, false);
            tile.anchoredPosition = CellPosition(cell);
            return tile;
        }

        private Sprite ParcelSpriteAt(Vector2Int cell) => _targets.Contains(cell) ? _deliveredParcelSprite : _parcelSprite;

        private static Vector2 CellPosition(Vector2Int cell) => new(
            (cell.x + 0.5f - Columns * 0.5f) * CellSize,
            (Rows * 0.5f - cell.y - 0.5f) * CellSize);
    }
}
