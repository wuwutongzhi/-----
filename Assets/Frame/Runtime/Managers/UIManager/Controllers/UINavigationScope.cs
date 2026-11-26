using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WWFrame.Managers.UIManager
{
    [DefaultExecutionOrder(-100)]
    internal sealed class UINavigationScope : MonoBehaviour
    {
        private readonly Dictionary<Selectable, Navigation> _savedNavigation = new();
        private Transform _foreground;
        private GameObject _previousSelection;
        private bool _hasForeground;

        public void SetForeground(Transform foreground)
        {
            if (!foreground && !_hasForeground) return;

            var events = EventSystem.current;
            RestoreNavigation();
            _foreground = foreground;

            if (!foreground)
            {
                _hasForeground = false;
                if (events)
                    events.SetSelectedGameObject(_previousSelection && _previousSelection.activeInHierarchy
                        ? _previousSelection : null);
                _previousSelection = null;
                return;
            }

            if (!_hasForeground)
            {
                _previousSelection = events ? events.currentSelectedGameObject : null;
                _hasForeground = true;
            }

            foreach (var selectable in Selectable.allSelectablesArray)
            {
                var original = selectable.navigation;
                var navigation = original;
                if (!selectable.transform.IsChildOf(foreground))
                {
                    navigation.mode = Navigation.Mode.None;
                }
                else if (navigation.mode == Navigation.Mode.Explicit)
                {
                    navigation.selectOnUp = InForeground(navigation.selectOnUp, foreground);
                    navigation.selectOnDown = InForeground(navigation.selectOnDown, foreground);
                    navigation.selectOnLeft = InForeground(navigation.selectOnLeft, foreground);
                    navigation.selectOnRight = InForeground(navigation.selectOnRight, foreground);
                }

                if (navigation.Equals(original)) continue;
                _savedNavigation.Add(selectable, original);
                selectable.navigation = navigation;
            }

            EnsureSelection(events);
        }

        private void Update()
        {
            if (_foreground) EnsureSelection(EventSystem.current);
        }

        private void OnDisable() => SetForeground(null);

        private void EnsureSelection(EventSystem events)
        {
            if (!events) return;
            var selected = events.currentSelectedGameObject;
            if (selected && selected.activeInHierarchy && selected.transform.IsChildOf(_foreground)) return;

            foreach (var selectable in _foreground.GetComponentsInChildren<Selectable>())
            {
                if (!selectable.IsActive() || !selectable.IsInteractable() ||
                    selectable.navigation.mode == Navigation.Mode.None) continue;
                events.SetSelectedGameObject(selectable.gameObject);
                return;
            }

            events.SetSelectedGameObject(null);
        }

        private static Selectable InForeground(Selectable selectable, Transform foreground)
            => selectable && selectable.transform.IsChildOf(foreground) ? selectable : null;

        private void RestoreNavigation()
        {
            foreach (var entry in _savedNavigation)
                if (entry.Key) entry.Key.navigation = entry.Value;
            _savedNavigation.Clear();
        }
    }
}
