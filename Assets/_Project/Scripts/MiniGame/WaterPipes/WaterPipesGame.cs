using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiniGames.WaterPipes
{
    public sealed class WaterPipesGame : MonoBehaviour
    {
        private const int GridWidth = 3;
        private const int TileCount = GridWidth * GridWidth;
        private const int SourceIndex = 3;
        private const int OutletIndex = 5;
        private const int East = 2;
        private const int West = 8;

        // Bits and offsets run clockwise from north.
        private static readonly int[] BaseMasks = { 6, 10, 12, 9, 3, 3, 3, 10, 9 };
        private static readonly Vector2Int[] DirectionOffsets =
        {
            new Vector2Int(0, -1),
            new Vector2Int(1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(-1, 0)
        };
        private static readonly int[] InitialTurns = { 1, 1, 2, 3, 2, 3, 1, 1, 1 };
        private static readonly Color32 DryColor = new Color32(72, 111, 114, 255);
        private static readonly Color32 WetColor = new Color32(39, 183, 146, 255);

        [SerializeField] private Button[] _tiles;
        [SerializeField] private RectTransform[] _pipes;
        [SerializeField] private Image _outlet;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text _movesLabel;
        [SerializeField] private Button _restartButton;

        private readonly int[] _turns = new int[TileCount];
        private readonly bool[] _wet = new bool[TileCount];
        private readonly Image[][] _pipeImages = new Image[TileCount][];
        private readonly UnityAction[] _tileActions = new UnityAction[TileCount];
        private readonly Queue<int> _pending = new Queue<int>(TileCount);
        private Color _outletDryColor;
        private int _moves;
        private bool _solved;

        private void Awake()
        {
            _outletDryColor = _outlet.color;
            for (int index = 0; index < TileCount; index++)
            {
                int tileIndex = index;
                _tileActions[index] = () => RotateTile(tileIndex);
                _pipeImages[index] = _pipes[index].GetComponentsInChildren<Image>(true);
            }
        }

        private void OnEnable()
        {
            for (int index = 0; index < TileCount; index++)
                _tiles[index].onClick.AddListener(_tileActions[index]);

            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            for (int index = 0; index < TileCount; index++)
                _tiles[index].onClick.RemoveListener(_tileActions[index]);

            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void StartRound()
        {
            Array.Copy(InitialTurns, _turns, TileCount);
            _moves = 0;
            RefreshBoard();
        }

        private void RotateTile(int index)
        {
            if (_solved)
                return;

            _turns[index] = (_turns[index] + 1) % 4;
            _moves++;
            RefreshBoard();
        }

        private void RefreshBoard()
        {
            TraceWater();
            _solved = _wet[OutletIndex] && (GetMask(OutletIndex) & East) != 0;

            for (int index = 0; index < TileCount; index++)
            {
                _pipes[index].localRotation = Quaternion.Euler(0f, 0f, -90f * _turns[index]);
                Color pipeColor = _wet[index] ? WetColor : DryColor;
                foreach (Image image in _pipeImages[index])
                    image.color = pipeColor;

                _tiles[index].interactable = !_solved;
            }

            _outlet.color = _solved ? (Color)WetColor : _outletDryColor;
            _movesLabel.SetText("步数 {0}", _moves);
            _statusLabel.text = _solved ? "水渠接通了！" : "旋转水管，接通出口";
        }

        private void TraceWater()
        {
            Array.Clear(_wet, 0, _wet.Length);
            if ((GetMask(SourceIndex) & West) == 0)
                return;

            _wet[SourceIndex] = true;
            _pending.Enqueue(SourceIndex);
            while (_pending.Count != 0)
            {
                int index = _pending.Dequeue();
                int mask = GetMask(index);
                var cell = new Vector2Int(index % GridWidth, index / GridWidth);

                for (int side = 0; side < DirectionOffsets.Length; side++)
                {
                    if ((mask & (1 << side)) == 0)
                        continue;

                    Vector2Int neighbor = cell + DirectionOffsets[side];
                    if (neighbor.x < 0 || neighbor.x >= GridWidth || neighbor.y < 0 || neighbor.y >= GridWidth)
                        continue;

                    int neighborIndex = neighbor.y * GridWidth + neighbor.x;
                    int incomingBit = 1 << ((side + 2) % 4);
                    if (_wet[neighborIndex] || (GetMask(neighborIndex) & incomingBit) == 0)
                        continue;

                    _wet[neighborIndex] = true;
                    _pending.Enqueue(neighborIndex);
                }
            }
        }

        private int GetMask(int index)
        {
            int turns = _turns[index];
            int mask = BaseMasks[index];
            return ((mask << turns) | (mask >> (4 - turns))) & 15;
        }
    }
}
