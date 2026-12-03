using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiniGames.DeepSeaSonar
{
    public sealed class SonarCellView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private Image _face;
        [SerializeField] private TMP_Text _label;

        private DeepSeaSonarGame _game;
        private int _index;

        internal void Bind(DeepSeaSonarGame game, int index)
        {
            _game = game;
            _index = index;
        }

        internal void Render(Sprite sprite, int nearbyReefs = 0)
        {
            _face.sprite = sprite;
            _label.gameObject.SetActive(nearbyReefs > 0);
            if (nearbyReefs > 0)
                _label.SetText("{0}", nearbyReefs);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button is PointerEventData.InputButton.Left or PointerEventData.InputButton.Right)
                _game?.OnCellClick(_index, eventData.button);
        }
    }
}
