using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWSave;

namespace DesktopGame
{
    public sealed class SaveSlotView : DesktopDialogView
    {
        [SerializeField] private Button _saveSlotClose;
        [SerializeField] private TMP_Text _saveSlotTitle;
        [SerializeField] private TMP_Text _saveSlotModeHint;
        [SerializeField] private RectTransform _saveSlotListContent;
        [SerializeField] private GameObject _saveSlotItemTemplate;

        private readonly List<GameObject> _spawnedSaveRows = new();
        private static readonly Color OsRowWhite = Color.white;
        private static readonly Color OsRowEmpty = new(0.965f, 0.978f, 0.990f, 1f);

        public Button Close => _saveSlotClose;

        public void Prepare(bool loadingGame, DesktopThemeConfig theme)
        {
            ClearSaveSlotRows();
            _saveSlotTitle.text = loadingGame ? "读取存档" : "保存进度";
            _saveSlotModeHint.text = "正在读取存档列表…";
            theme?.AttachSoftShadow(transform, spread: 18f, offset: new Vector2(0f, -5f), rounded: true, alphaScale: 0.95f);
        }

        public void PopulateSaveSlots(IReadOnlyList<ManualSlotInfo> slots, bool isAutoSave, Action<int> save)
        {
            ClearSaveSlotRows();
            _saveSlotModeHint.text = isAutoSave ? "可以将当前进度另外保存到任意手动槽位。" : "请选择要保存到的槽位。";

            foreach (var slot in slots)
            {
                SpawnSaveSlotRow(slot.Title, slot.SavedSlot, slot.IsOccupied ? "覆盖保存" : "存入此槽",
                    () => save(slot.Index), null);
            }
        }

        public void PopulateLoadSlots(SaveSlot autoSlot, IReadOnlyList<ManualSlotInfo> slots,
            Action<string> load, Action<string> delete)
        {
            ClearSaveSlotRows();
            _saveSlotModeHint.text = "请选择要读取的存档。";
            AddLoadSlot("自动存档", autoSlot);
            foreach (var slot in slots)
                AddLoadSlot(slot.Title, slot.SavedSlot);

            void AddLoadSlot(string title, SaveSlot slot) =>
                SpawnSaveSlotRow(title, slot, "读取",
                    slot != null ? () => load(slot.Id) : null, slot != null ? () => delete(slot.Id) : null);
        }

        private void SpawnSaveSlotRow(string title, SaveSlot slot, string actionLabel, Action action, Action delete)
        {
            var item = Instantiate(_saveSlotItemTemplate, _saveSlotListContent);
            item.name = slot?.Id ?? title;
            item.GetComponent<Image>().color = slot != null ? OsRowWhite : OsRowEmpty;
            item.transform.Find("Title").GetComponent<TMP_Text>().text = title;
            item.transform.Find("Time").GetComponent<TMP_Text>().text = slot != null
                ? $"上次保存：{slot.SavedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "空槽位";

            var primary = item.transform.Find("PrimaryButton").GetComponent<Button>();
            primary.gameObject.SetActive(action != null);
            if (action != null)
            {
                primary.GetComponentInChildren<TMP_Text>(true).text = actionLabel;
                primary.onClick.AddListener(() => action());
            }

            var deleteButton = item.transform.Find("DeleteButton").GetComponent<Button>();
            deleteButton.gameObject.SetActive(delete != null);
            if (delete != null)
            {
                var primaryRect = (RectTransform)primary.transform;
                primaryRect.anchoredPosition += new Vector2(-primaryRect.sizeDelta.x - 8f, 0f);
                deleteButton.onClick.AddListener(() => delete());
            }

            item.SetActive(true);
            _spawnedSaveRows.Add(item);
        }

        public void ClearSaveSlotRows()
        {
            for (int i = 0; i < _spawnedSaveRows.Count; i++)
            {
                if (_spawnedSaveRows[i] != null)
                {
                    _spawnedSaveRows[i].SetActive(false);
                    Destroy(_spawnedSaveRows[i]);
                }
            }
            _spawnedSaveRows.Clear();
        }

    }
}
