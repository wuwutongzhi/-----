using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public sealed class ComputerView : DesktopWindowView
    {
        [SerializeField] private Button _home;
        [SerializeField] private Button _documents;
        [SerializeField] private Button _downloads;
        [SerializeField] private Button _startupMessage;
        [SerializeField] private Button _note;
        [SerializeField] private Button _petReadme;
        [SerializeField] private GameObject _rootPage;
        [SerializeField] private GameObject _documentsPage;
        [SerializeField] private GameObject _downloadsPage;
        [SerializeField] private GameObject _filePage;
        [SerializeField] private TMP_Text _path;
        [SerializeField] private TMP_Text _fileName;
        [SerializeField] private TMP_Text _fileText;

        public Button Home => _home;
        public Button Documents => _documents;
        public Button Downloads => _downloads;
        public Button StartupMessage => _startupMessage;
        public Button Note => _note;
        public Button PetReadme => _petReadme;

        public void ShowRoot() => Show(_rootPage, "我的电脑");
        public void ShowDocuments() => Show(_documentsPage, "我的电脑  /  文档");
        public void ShowDownloads() => Show(_downloadsPage, "我的电脑  /  下载");

        public void ShowFile(string path, string name, string text)
        {
            _fileName.text = name;
            _fileText.text = text;
            Show(_filePage, path);
        }

        private void Show(GameObject page, string path)
        {
            _rootPage.SetActive(page == _rootPage);
            _documentsPage.SetActive(page == _documentsPage);
            _downloadsPage.SetActive(page == _downloadsPage);
            _filePage.SetActive(page == _filePage);
            _path.text = path;
        }
    }
}
