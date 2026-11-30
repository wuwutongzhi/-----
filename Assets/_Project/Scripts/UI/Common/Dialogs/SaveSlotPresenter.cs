using System;
using System.Collections.Generic;
using WWFrame.Managers.UIManager;
using WWSave;

namespace DesktopGame
{
    [UIPrefab("Game/UI/SaveSlots")]
    public sealed class SaveSlotPresenter : UIModalPresenter<SaveSlotView>, IConfigurable<SaveSlotPresenter.Options>
    {
        public readonly struct Options
        {
            public readonly bool LoadMode;
            public readonly DesktopThemeConfig Theme;

            public Options(bool loadMode, DesktopThemeConfig theme)
            {
                LoadMode = loadMode;
                Theme = theme;
            }
        }

        private Options _options;

        public void Configure(Options options) => _options = options;

        protected override void OnBeforeShow()
        {
            View.Prepare(_options.LoadMode, _options.Theme);
            View.Close.onClick.AddListener(Hide);
            View.CancelRequested += Hide;
        }

        protected override void OnAfterHide()
        {
            View.Close.onClick.RemoveListener(Hide);
            View.CancelRequested -= Hide;
            View.ClearSaveSlotRows();
        }

        public void PopulateSaveSlots(IReadOnlyList<ManualSlotInfo> slots, bool autoSave, Action<int> save)
            => View.PopulateSaveSlots(slots, autoSave, save);

        public void PopulateLoadSlots(SaveSlot autoSlot, IReadOnlyList<ManualSlotInfo> slots, Action<string> load, Action<string> delete)
            => View.PopulateLoadSlots(autoSlot, slots, load, delete);
    }
}
