using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DesktopGame
{
    internal enum PetMenuItemKind
    {
        Speech,
        Action,
        Form,
        Skill,
        Outfit,
        Dismiss
    }

    internal readonly struct PetMenuItem
    {
        public readonly string Label;
        public readonly PetMenuItemKind Kind;
        public readonly Action Execute;

        public PetMenuItem(string label, PetMenuItemKind kind, Action execute)
        {
            Label = label;
            Kind = kind;
            Execute = execute;
        }
    }

    public sealed class DesktopPetCompactMenu : MonoBehaviour
    {
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _description;
        [SerializeField] private RectTransform _rowsRoot;
        [SerializeField] private Button _rowTemplate;
        [SerializeField] private Image _badge;
        [SerializeField] private Image _avatar;
        [SerializeField] private Sprite _defaultAvatar;
        [SerializeField] private Sprite _speechIcon;
        [SerializeField] private Sprite _actionIcon;
        [SerializeField] private Sprite _formIcon;
        [SerializeField] private Sprite _skillIcon;
        [SerializeField] private Sprite _outfitIcon;
        [SerializeField] private Sprite _dismissIcon;
        [SerializeField] private float _headerHeight = 74f;
        [SerializeField] private float _rowGap = 5f;
        [SerializeField] private float _bottomPadding = 12f;

        private readonly List<Button> _rows = new();
        private GameObject _previousSelection;

        internal void Show(Vector2 screenPosition, string title, string description,
            IReadOnlyList<PetMenuItem> items, bool useRadialPalette, Sprite avatar, Rect petScreenBounds, Action close)
        {
            _title.text = title;
            _description.text = description;
            _badge.color = useRadialPalette ? new Color(0.89f, 0.85f, 0.98f) : new Color(0.83f, 0.92f, 0.97f);
            _avatar.sprite = avatar != null ? avatar : _defaultAvatar;

            float rowHeight = ((RectTransform)_rowTemplate.transform).rect.height;
            for (int i = 0; i < items.Count; i++)
            {
                var row = i < _rows.Count ? _rows[i] : AddRow();
                var item = items[i];
                row.name = item.Kind + "Command";
                row.GetComponentInChildren<TMP_Text>(true).text = item.Label;
                row.transform.Find("Icon").GetComponent<Image>().sprite = GetIcon(item.Kind);
                var rect = (RectTransform)row.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -i * (rowHeight + _rowGap));
                row.onClick.RemoveAllListeners();
                row.onClick.AddListener(() =>
                {
                    close();
                    item.Execute?.Invoke();
                });
                row.gameObject.SetActive(true);
            }
            for (int i = items.Count; i < _rows.Count; i++)
            {
                _rows[i].onClick.RemoveAllListeners();
                _rows[i].gameObject.SetActive(false);
            }

            for (int i = 0; i < items.Count; i++)
            {
                _rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? _rows[i - 1] : _rows[items.Count - 1],
                    selectOnDown = i + 1 < items.Count ? _rows[i + 1] : _rows[0]
                };
            }

            float height = _headerHeight + rowHeight * items.Count + _rowGap * Mathf.Max(0, items.Count - 1) + _bottomPadding;
            Place(screenPosition, height, petScreenBounds);
            _previousSelection = EventSystem.current?.currentSelectedGameObject;
            gameObject.SetActive(true);
            if (items.Count > 0 && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_rows[0].gameObject);
        }

        internal void ClearCommands()
        {
            foreach (var row in _rows)
                if (row != null)
                    row.onClick.RemoveAllListeners();
        }

        private Button AddRow()
        {
            var row = Instantiate(_rowTemplate, _rowsRoot);
            _rows.Add(row);
            return row;
        }

        private void Place(Vector2 screenPosition, float height, Rect petScreenBounds)
        {
            var menu = (RectTransform)transform;
            var parent = (RectTransform)menu.parent;
            menu.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPosition, null, out var pointer);

            Rect bounds = parent.rect;
            Rect occupied = DesktopPetView.ScreenRectToLocal(parent, petScreenBounds);
            float width = menu.rect.width;
            const float edge = 18f;
            const float cursorGap = 16f;
            float minX = bounds.xMin + edge;
            float maxX = bounds.xMax - width - edge;
            float right = occupied.xMax + cursorGap;
            float left = occupied.xMin - width - cursorGap;
            float x = right <= maxX ? right : left >= minX ? left : pointer.x + cursorGap;
            float y = pointer.y - height >= bounds.yMin + edge + 64f
                ? pointer.y : pointer.y + height;
            menu.anchoredPosition = new Vector2(
                Mathf.Clamp(x, minX, maxX),
                Mathf.Clamp(y, bounds.yMin + height + edge + 64f, bounds.yMax - edge));
        }

        private Sprite GetIcon(PetMenuItemKind kind) => kind switch
        {
            PetMenuItemKind.Speech => _speechIcon,
            PetMenuItemKind.Action => _actionIcon,
            PetMenuItemKind.Form => _formIcon,
            PetMenuItemKind.Skill => _skillIcon,
            PetMenuItemKind.Outfit => _outfitIcon,
            _ => _dismissIcon
        };

        private void OnDisable()
        {
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null &&
                events.currentSelectedGameObject.transform.IsChildOf(transform))
                events.SetSelectedGameObject(_previousSelection != null && _previousSelection.activeInHierarchy
                    ? _previousSelection : null);
            _previousSelection = null;
        }
    }
}
