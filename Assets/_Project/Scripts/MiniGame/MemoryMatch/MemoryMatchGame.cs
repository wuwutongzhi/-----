using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiniGames.MemoryMatch
{
    public sealed class MemoryMatchGame : MonoBehaviour
    {
        private const int PairCount = 6;
        private const int CardCount = PairCount * 2;
        private const double MismatchSeconds = 0.65;

        private static readonly string[] FaceLabels = { "A", "B", "C", "D", "E", "F" };
        private static readonly Color32[] FaceColors =
        {
            new Color32(248, 188, 162, 255),
            new Color32(169, 225, 191, 255),
            new Color32(177, 211, 251, 255),
            new Color32(250, 222, 155, 255),
            new Color32(217, 191, 250, 255),
            new Color32(247, 186, 207, 255)
        };
        private static readonly Color32 BackColor = new Color32(52, 69, 103, 255);
        private static readonly Color32 BackInk = new Color32(209, 223, 250, 255);
        private static readonly Color32 FaceInk = new Color32(44, 39, 62, 255);

        [SerializeField] private Button[] _cards;
        [SerializeField] private TMP_Text[] _cardLabels;
        [SerializeField] private TMP_Text _statusLabel;
        [SerializeField] private TMP_Text _movesLabel;
        [SerializeField] private Button _restartButton;

        private readonly int[] _faceValues = new int[CardCount];
        private readonly UnityAction[] _cardActions = new UnityAction[CardCount];
        private int _firstCard;
        private int _secondCard;
        private int _matchedPairs;
        private int _moves;
        private double _faceDownAt;

        private void Awake()
        {
            for (int index = 0; index < CardCount; index++)
            {
                int cardIndex = index;
                _cardActions[index] = () => RevealCard(cardIndex);
            }
        }

        private void OnEnable()
        {
            for (int index = 0; index < CardCount; index++)
                _cards[index].onClick.AddListener(_cardActions[index]);

            _restartButton.onClick.AddListener(StartRound);
            StartRound();
        }

        private void OnDisable()
        {
            for (int index = 0; index < CardCount; index++)
                _cards[index].onClick.RemoveListener(_cardActions[index]);

            _restartButton.onClick.RemoveListener(StartRound);
        }

        private void Update()
        {
            if (_secondCard < 0 || Time.unscaledTimeAsDouble < _faceDownAt)
                return;

            ShowCard(_firstCard, false);
            ShowCard(_secondCard, false);
            _firstCard = -1;
            _secondCard = -1;
            ShowProgress();
        }

        private void StartRound()
        {
            _firstCard = -1;
            _secondCard = -1;
            _matchedPairs = 0;
            _moves = 0;

            for (int index = 0; index < CardCount; index++)
                _faceValues[index] = index % PairCount;

            for (int index = CardCount - 1; index > 0; index--)
            {
                int swapIndex = Random.Range(0, index + 1);
                (_faceValues[index], _faceValues[swapIndex]) = (_faceValues[swapIndex], _faceValues[index]);
            }

            for (int index = 0; index < CardCount; index++)
                ShowCard(index, false);

            _movesLabel.SetText("步数 {0}", _moves);
            _statusLabel.text = "翻出 6 对相同字母";
        }

        private void RevealCard(int index)
        {
            if (_secondCard >= 0 || !_cards[index].interactable)
                return;

            ShowCard(index, true);
            if (_firstCard < 0)
            {
                _firstCard = index;
                _statusLabel.text = "再翻一张牌";
                return;
            }

            _movesLabel.SetText("步数 {0}", ++_moves);
            if (_faceValues[_firstCard] == _faceValues[index])
            {
                _firstCard = -1;
                _matchedPairs++;
                ShowProgress();
                return;
            }

            _secondCard = index;
            _faceDownAt = Time.unscaledTimeAsDouble + MismatchSeconds;
            _statusLabel.text = "没配对上";
        }

        private void ShowProgress()
        {
            if (_matchedPairs == PairCount)
                _statusLabel.text = "全部配对成功！";
            else
                _statusLabel.SetText("已配对 {0} / {1}", _matchedPairs, PairCount);
        }

        private void ShowCard(int index, bool faceUp)
        {
            int face = _faceValues[index];
            var card = _cards[index];
            card.targetGraphic.color = faceUp ? FaceColors[face] : BackColor;
            card.interactable = !faceUp;

            var label = _cardLabels[index];
            label.text = faceUp ? FaceLabels[face] : "?";
            label.color = faceUp ? FaceInk : BackInk;
        }
    }
}
