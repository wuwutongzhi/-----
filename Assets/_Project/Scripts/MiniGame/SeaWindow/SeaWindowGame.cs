using MiniGames.Desktop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGames.SeaWindow
{
    public sealed class SeaWindowGame : MonoBehaviour
    {
        private const int GridSide = 3;
        private const int CellCount = GridSide * GridSide;
        private const int EmptyTile = CellCount - 1;
        private const int ShuffleSteps = 14;
        private const int MinimumShuffleDistance = 6;
        private const int ShuffleAttempts = 16;

        private static readonly int[] FallbackWalk = { 7, 6, 3, 0, 1, 2, 5, 4, 7, 8, 5, 2, 1, 4 };

        [SerializeField] private Button[] _cells;
        [SerializeField] private Sprite[] _picturePieces;
        [SerializeField] private TMP_Text[] _tileNumbers;
        [SerializeField] private Button _shuffleButton;
        [SerializeField] private TMP_Text _movesText;
        [SerializeField] private TMP_Text _statusText;

        private readonly int[] _tiles = new int[CellCount];
        private readonly Image[] _cellImages = new Image[CellCount];
        private MiniGameWindow _window;
        private int _emptyIndex;
        private int _moves;
        private bool _solved;

        private void Awake()
        {
            _window = GetComponentInParent<MiniGameWindow>();
            for (int index = 0; index < CellCount; index++)
            {
                int cell = index;
                _cellImages[cell] = (Image)_cells[cell].targetGraphic;
                _cells[cell].onClick.AddListener(() => TryMove(cell));
            }

            _shuffleButton.onClick.AddListener(() =>
            {
                if (_window.IsFrontmost)
                    Shuffle();
            });
            Shuffle();
        }

        private void TryMove(int cell)
        {
            if (_solved || !_window.IsFrontmost || Distance(cell, _emptyIndex) != 1)
                return;

            Slide(cell);
            _movesText.SetText("步数 {0}", ++_moves);
            _solved = PuzzleDistance() == 0;
            if (_solved)
                _statusText.SetText("拼好了！");
            RenderBoard();
        }

        private void Shuffle()
        {
            int[] previousBoard = (int[])_tiles.Clone();
            var choices = new int[4];
            bool shuffled = false;
            for (int attempt = 0; attempt < ShuffleAttempts; attempt++)
            {
                RestoreSolvedTiles();
                int previousEmpty = -1;
                for (int step = 0; step < ShuffleSteps; step++)
                {
                    int choiceCount = 0;
                    for (int cell = 0; cell < CellCount; cell++)
                    {
                        if (cell != previousEmpty && Distance(cell, _emptyIndex) == 1)
                            choices[choiceCount++] = cell;
                    }

                    previousEmpty = _emptyIndex;
                    Slide(choices[Random.Range(0, choiceCount)]);
                }

                if (PuzzleDistance() >= MinimumShuffleDistance && !Matches(previousBoard))
                {
                    shuffled = true;
                    break;
                }
            }

            if (!shuffled)
            {
                // Both orientations of this legal walk stay at least six moves from the goal.
                bool transpose = Random.Range(0, 2) == 0;
                ApplyFallbackWalk(transpose);
                if (Matches(previousBoard))
                    ApplyFallbackWalk(!transpose);
            }

            _moves = 0;
            _solved = false;
            _movesText.SetText("步数 {0}", 0);
            _statusText.SetText("点击空格旁的拼块，拼出完整海景。");
            RenderBoard();
        }

        private void ApplyFallbackWalk(bool transpose)
        {
            RestoreSolvedTiles();
            foreach (int cell in FallbackWalk)
                Slide(transpose ? cell % GridSide * GridSide + cell / GridSide : cell);
        }

        private void RestoreSolvedTiles()
        {
            for (int index = 0; index < CellCount; index++)
                _tiles[index] = index;
            _emptyIndex = EmptyTile;
        }

        private void Slide(int cell)
        {
            _tiles[_emptyIndex] = _tiles[cell];
            _tiles[cell] = EmptyTile;
            _emptyIndex = cell;
        }

        private int PuzzleDistance()
        {
            int distance = 0;
            for (int cell = 0; cell < CellCount; cell++)
            {
                int tile = _tiles[cell];
                if (tile != EmptyTile)
                    distance += Distance(cell, tile);
            }
            return distance;
        }

        private static int Distance(int first, int second) =>
            Mathf.Abs(first / GridSide - second / GridSide) + Mathf.Abs(first % GridSide - second % GridSide);

        private bool Matches(int[] previousBoard)
        {
            for (int cell = 0; cell < CellCount; cell++)
            {
                if (_tiles[cell] != previousBoard[cell])
                    return false;
            }
            return true;
        }

        private void RenderBoard()
        {
            for (int cell = 0; cell < CellCount; cell++)
            {
                int tile = _tiles[cell];
                bool hasTile = tile != EmptyTile;
                bool showPicture = hasTile || _solved;
                _cellImages[cell].sprite = showPicture ? _picturePieces[tile] : null;
                _cellImages[cell].enabled = showPicture;
                _cells[cell].interactable = !_solved && Distance(cell, _emptyIndex) == 1;

                bool showBadge = hasTile && !_solved;
                var label = _tileNumbers[cell];
                label.transform.parent.gameObject.SetActive(showBadge);
                if (showBadge)
                    label.SetText("{0}", tile + 1);
            }
        }
    }
}
