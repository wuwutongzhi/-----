using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWFrame.Managers.UIManager;
using WWSave;

namespace DesktopGame
{
    public sealed class MainMenuView : UIView
    {
        [Header("Primary Vertical Menu (3 Entries)")]
        [SerializeField] private Button _newGame;
        [SerializeField] private Button _loadToggle;
        [SerializeField] private Button _optionsToggle;

        [Header("Modal Backdrop")]
        [SerializeField] private Button _modalBackdrop;

        [Header("OS-Style Options Window")]
        [SerializeField] private GameObject _optionsPanel;
        [SerializeField] private Button _optionsClose;
        [SerializeField] private Button _autoSaveButton;
        [SerializeField] private Image _autoSaveBg;
        [SerializeField] private TMP_Text _autoSaveLabel;
        [SerializeField] private Button _manualSaveButton;
        [SerializeField] private Image _manualSaveBg;
        [SerializeField] private TMP_Text _manualSaveLabel;
        [SerializeField] private TMP_Text _saveModeHint;

        [Header("OS-Style Load Save Window")]
        [SerializeField] private GameObject _loadPanel;
        [SerializeField] private Button _loadClose;
        [SerializeField] private RectTransform _loadListContent;
        [SerializeField] private GameObject _loadItemTemplate;

        private readonly List<GameObject> _spawnedSlotItems = new();

        private static readonly Color OsNavy = new(0.102f, 0.188f, 0.294f, 1f);        // #1A304B
        private static readonly Color OsTextDark = new(0.090f, 0.188f, 0.290f, 1f);    // #17304A
        private static readonly Color OsSoftBg = new(0.925f, 0.957f, 0.980f, 1f);      // #ECF4FA
        private static readonly Color OsRowWhite = new(1f, 1f, 1f, 1f);
        private static readonly Color OsRowAutoTint = new(0.925f, 0.969f, 0.988f, 1f);
        private static readonly Color OsRowEmpty = new(0.965f, 0.978f, 0.990f, 1f);

        public Button NewGame => _newGame;
        public Button LoadToggle => _loadToggle;
        public Button OptionsToggle => _optionsToggle;
        public Button ModalBackdrop => _modalBackdrop;
        public Button OptionsClose => _optionsClose;
        public Button AutoSaveButton => _autoSaveButton;
        public Button ManualSaveButton => _manualSaveButton;
        public Button LoadClose => _loadClose;
        public bool IsOptionsOpen => _optionsPanel != null && _optionsPanel.activeSelf;
        public bool IsLoadOpen => _loadPanel != null && _loadPanel.activeSelf;

        public void SetButtonsInteractable(bool interactable)
        {
            if (_newGame != null) _newGame.interactable = interactable;
            if (_loadToggle != null) _loadToggle.interactable = interactable;
            if (_optionsToggle != null) _optionsToggle.interactable = interactable;
        }

        public void CloseAllModals()
        {
            if (_optionsPanel != null) _optionsPanel.SetActive(false);
            if (_loadPanel != null) _loadPanel.SetActive(false);
            if (_modalBackdrop != null) _modalBackdrop.gameObject.SetActive(false);
        }

        public void ShowOptionsPanel()
        {
            if (_loadPanel != null) _loadPanel.SetActive(false);
            if (_modalBackdrop != null) _modalBackdrop.gameObject.SetActive(true);
            if (_optionsPanel != null) _optionsPanel.SetActive(true);
        }

        public void ShowLoadPanel()
        {
            if (_optionsPanel != null) _optionsPanel.SetActive(false);
            if (_modalBackdrop != null) _modalBackdrop.gameObject.SetActive(true);
            if (_loadPanel != null) _loadPanel.SetActive(true);
        }

        public void SetSaveModeVisual(bool isAutoSave)
        {
            if (_autoSaveBg != null) _autoSaveBg.color = isAutoSave ? OsNavy : OsSoftBg;
            if (_autoSaveLabel != null) _autoSaveLabel.color = isAutoSave ? Color.white : OsTextDark;
            if (_manualSaveBg != null) _manualSaveBg.color = isAutoSave ? OsSoftBg : OsNavy;
            if (_manualSaveLabel != null) _manualSaveLabel.color = isAutoSave ? OsTextDark : Color.white;

            if (_saveModeHint != null)
            {
                _saveModeHint.text = isAutoSave
                    ? "自动存档：编辑桌宠轮盘动作后自动写入硬盘，下次读取即可恢复。"
                    : "手动存档：编辑动作后不会自动写入，需要通过左下角「开始 → 存档」手选槽位保存。";
            }
        }

        public void PopulateLoadSlots(
            SaveSlot latestAutoSlot,
            IReadOnlyList<ManualSlotInfo> manualSlots,
            Action<string> onLoadClicked,
            Action<string> onDeleteClicked)
        {
            ClearSaveSlots();
            if (_loadItemTemplate == null || _loadListContent == null)
                return;

            _loadItemTemplate.SetActive(false);

            // Top row: AutoSave slot
            SpawnSlotRow(
                rowName: "SaveSlot_Auto",
                title: "自动存档",
                subtitle: latestAutoSlot != null
                    ? $"上次保存：{latestAutoSlot.SavedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                    : "暂无自动存档",
                isOccupied: latestAutoSlot != null,
                rowBg: latestAutoSlot != null ? OsRowAutoTint : OsRowEmpty,
                slotId: latestAutoSlot?.Id,
                onLoadClicked: onLoadClicked,
                onDeleteClicked: onDeleteClicked);

            // Fixed 5 manual slots
            if (manualSlots != null)
            {
                for (int i = 0; i < manualSlots.Count; i++)
                {
                    var info = manualSlots[i];
                    SpawnSlotRow(
                        rowName: "SaveSlot_" + info.SlotId,
                        title: info.Title,
                        subtitle: info.IsOccupied
                            ? $"上次保存：{info.SavedSlot.SavedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
                            : "空槽位",
                        isOccupied: info.IsOccupied,
                        rowBg: info.IsOccupied ? OsRowWhite : OsRowEmpty,
                        slotId: info.IsOccupied ? info.SlotId : null,
                        onLoadClicked: onLoadClicked,
                        onDeleteClicked: onDeleteClicked);
                }
            }
        }

        private void SpawnSlotRow(
            string rowName,
            string title,
            string subtitle,
            bool isOccupied,
            Color rowBg,
            string slotId,
            Action<string> onLoadClicked,
            Action<string> onDeleteClicked)
        {
            var item = Instantiate(_loadItemTemplate, _loadListContent);
            item.name = rowName;
            item.SetActive(true);

            var bg = item.GetComponent<Image>();
            if (bg != null)
                bg.color = rowBg;

            var titleText = item.transform.Find("Title")?.GetComponent<TMP_Text>();
            var timeText = item.transform.Find("Time")?.GetComponent<TMP_Text>();
            var loadBtn = item.transform.Find("LoadButton")?.GetComponent<Button>();
            var delBtn = item.transform.Find("DeleteButton")?.GetComponent<Button>();

            if (titleText != null)
                titleText.text = title;
            if (timeText != null)
                timeText.text = subtitle;

            if (loadBtn != null)
            {
                loadBtn.gameObject.SetActive(isOccupied);
                if (isOccupied && !string.IsNullOrEmpty(slotId))
                {
                    string captured = slotId;
                    loadBtn.onClick.AddListener(() => onLoadClicked?.Invoke(captured));
                }
            }

            if (delBtn != null)
            {
                delBtn.gameObject.SetActive(isOccupied);
                if (isOccupied && !string.IsNullOrEmpty(slotId))
                {
                    string captured = slotId;
                    delBtn.onClick.AddListener(() => onDeleteClicked?.Invoke(captured));
                }
            }

            _spawnedSlotItems.Add(item);
        }

        public void ClearSaveSlots()
        {
            for (int i = 0; i < _spawnedSlotItems.Count; i++)
            {
                if (_spawnedSlotItems[i] != null)
                    Destroy(_spawnedSlotItems[i]);
            }
            _spawnedSlotItems.Clear();
        }
    }
}
