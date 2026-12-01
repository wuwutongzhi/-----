using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class XSiteProfileRow : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _avatar;
        [SerializeField] private TMP_Text _name;
        [SerializeField] private TMP_Text _handle;

        public Button Button => _button;

        public void ShowProfile(XSiteProfile profile)
        {
            _avatar.sprite = profile.Avatar;
            _name.text = profile.Name;
            _handle.text = profile.Handle;
        }
    }
}
