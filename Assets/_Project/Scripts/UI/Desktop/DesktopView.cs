using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public sealed class DesktopView : UIView
    {
        [SerializeField] private Button _background;
        [SerializeField] private Button _computer;
        [SerializeField] private Button _browser;
        [SerializeField] private Button _pet;
        [SerializeField] private Button _stage;
        [SerializeField] private Button _game;
        [SerializeField] private Button _start;
        [SerializeField] private Button _save;
        [SerializeField] private TMP_Text _saveLabel;
        [SerializeField] private Button _shutdown;
        [SerializeField] private Button _computerTask;
        [SerializeField] private Button _browserTask;
        [SerializeField] private Button _stageTask;
        [SerializeField] private GameObject _startMenu;
        [SerializeField] private GameObject _petNotice;
        [SerializeField] private TMP_Text _petNoticeMessage;
        [SerializeField] private TMP_Text _clock;

        [Header("OS-Style Manual Save Slot Picker")]
        [SerializeField] private Button _saveSlotBackdrop;
        [SerializeField] private GameObject _saveSlotPanel;
        [SerializeField] private Button _saveSlotClose;
        [SerializeField] private TMP_Text _saveSlotModeHint;
        [SerializeField] private RectTransform _saveSlotListContent;
        [SerializeField] private GameObject _saveSlotItemTemplate;

        private readonly List<GameObject> _spawnedSaveRows = new();
        private float _nextClockUpdate;
        private float _petNoticeUntil;

        private static readonly Color OsRowWhite = new(1f, 1f, 1f, 1f);
        private static readonly Color OsRowEmpty = new(0.965f, 0.978f, 0.990f, 1f);

        public Button Background => _background;
        public Button Computer => _computer;
        public Button Browser => _browser;
        public Button Pet => _pet;
        public Button Stage => _stage;
        public Button Game => _game;
        public Button Start => _start;
        public Button Save => _save;
        public Button Shutdown => _shutdown;
        public Button ComputerTask => _computerTask;
        public Button BrowserTask => _browserTask;
        public Button StageTask => _stageTask;
        public Button SaveSlotBackdrop => _saveSlotBackdrop;
        public Button SaveSlotClose => _saveSlotClose;
        public bool IsSaveSlotPanelOpen => _saveSlotPanel != null && _saveSlotPanel.activeSelf;

        public void ResetDesktop()
        {
            CloseMenu();
            HideSaveSlotPanel();
            if (_petNotice != null)
                _petNotice.SetActive(false);
            SetComputerOpen(false);
            SetBrowserOpen(false);
            SetStageOpen(false);
            UpdateClock();
        }

        public void ToggleMenu()
        {
            if (_startMenu != null)
                _startMenu.SetActive(!_startMenu.activeSelf);
        }

        public void CloseMenu()
        {
            if (_startMenu != null)
                _startMenu.SetActive(false);
        }

        public void SetComputerOpen(bool open)
        {
            if (_computerTask != null)
                _computerTask.gameObject.SetActive(open);
        }

        public void SetBrowserOpen(bool open)
        {
            if (_browserTask != null)
                _browserTask.gameObject.SetActive(open);
        }
        public void SetStageOpen(bool open)
        {
            if (_stageTask != null)
                _stageTask.gameObject.SetActive(open);
        }

        public void UpdateSaveButtonState(bool isAutoSave, bool hasUnsavedChanges)
        {
            if (_saveLabel == null)
                return;

            if (isAutoSave)
                _saveLabel.text = "存档";
            else
                _saveLabel.text = hasUnsavedChanges ? "存档 (未保存*)" : "存档";
        }

        public void ShowSaveSlotPanel(bool isAutoSave)
        {
            CloseMenu();
            if (_saveSlotBackdrop != null)
                _saveSlotBackdrop.gameObject.SetActive(true);
            if (_saveSlotModeHint != null)
            {
                _saveSlotModeHint.text = isAutoSave
                    ? "当前为自动存档模式，你也可以手动将进度额外备份到下方任意槽位。"
                    : "请选择要保存到的存档槽位（保存后即可在主菜单「读取」中加载）。";
            }
            if (_saveSlotPanel != null)
                _saveSlotPanel.SetActive(true);
        }

        public void HideSaveSlotPanel()
        {
            if (_saveSlotPanel != null)
                _saveSlotPanel.SetActive(false);
            if (_saveSlotBackdrop != null)
                _saveSlotBackdrop.gameObject.SetActive(false);
        }

        public void PopulateManualSaveSlots(IReadOnlyList<ManualSlotInfo> slots, Action<int> onSaveToSlotClicked)
        {
            ClearSaveSlotRows();
            if (_saveSlotItemTemplate == null || _saveSlotListContent == null || slots == null)
                return;

            _saveSlotItemTemplate.SetActive(false);

            for (int i = 0; i < slots.Count; i++)
            {
                var info = slots[i];
                int slotIdx = info.Index;

                var item = Instantiate(_saveSlotItemTemplate, _saveSlotListContent);
                item.name = "ManualSaveSlot_" + slotIdx;
                item.SetActive(true);

                var bg = item.GetComponent<Image>();
                if (bg != null)
                    bg.color = info.IsOccupied ? OsRowWhite : OsRowEmpty;

                var titleText = item.transform.Find("Title")?.GetComponent<TMP_Text>();
                var timeText = item.transform.Find("Time")?.GetComponent<TMP_Text>();
                var saveBtn = item.transform.Find("SaveButton")?.GetComponent<Button>();
                var saveBtnLabel = saveBtn != null ? saveBtn.GetComponentInChildren<TMP_Text>(true) : null;

                if (titleText != null)
                    titleText.text = info.Title;
                if (timeText != null)
                {
                    timeText.text = info.IsOccupied
                        ? $"上次保存：{info.SavedSlot.SavedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                        : "空槽位";
                }
                if (saveBtnLabel != null)
                    saveBtnLabel.text = info.IsOccupied ? "覆盖保存" : "存入此槽";
                if (saveBtn != null)
                    saveBtn.onClick.AddListener(() => onSaveToSlotClicked?.Invoke(slotIdx));

                _spawnedSaveRows.Add(item);
            }
        }

        public void ClearSaveSlotRows()
        {
            for (int i = 0; i < _spawnedSaveRows.Count; i++)
            {
                if (_spawnedSaveRows[i] != null)
                    Destroy(_spawnedSaveRows[i]);
            }
            _spawnedSaveRows.Clear();
        }

        public void ShowToast(string message)
        {
            CloseMenu();
            if (_petNotice == null)
                return;
            if (_petNoticeMessage != null)
                _petNoticeMessage.text = message;
            _petNoticeUntil = Time.unscaledTime + 2.4f;
            _petNotice.SetActive(true);
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextClockUpdate)
                UpdateClock();

            if (_petNotice != null && _petNotice.activeSelf && Time.unscaledTime >= _petNoticeUntil)
                _petNotice.SetActive(false);
        }

        private void UpdateClock()
        {
            _clock.text = DateTime.Now.ToString("HH:mm");
            _nextClockUpdate = Time.unscaledTime + 0.5f;
        }
    }
}
