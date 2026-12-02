using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWAudio;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    /// <summary>
    /// Manages modal Rename and Folder Picker dialogs backed by UIManager.Modal&lt;DesktopDialogPresenter&gt;().
    /// </summary>
    internal sealed class DesktopModalDialogController
    {
        private static readonly Color TextPrimary = AeroTheme.TextPrimary;
        private static readonly Color TextMuted = AeroTheme.TextMuted;
        private static readonly Color BorderColor = AeroTheme.Divider;
        private static readonly Color AccentBg = AeroTheme.AccentSoft;
        private static readonly Color AccentHover = AeroTheme.SelectionBorder;
        private static readonly Color NavyBg = AeroTheme.Accent;

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly IUIManager _ui;
        private readonly DesktopThemeConfig _theme;
        private readonly IAudioService _audio;
        private readonly Func<TMP_FontAsset> _fontProvider;
        private readonly Func<Sprite> _folderSpriteProvider;
        private readonly Action _hideContextMenu;

        // Rename dialog
        private DesktopDialogPresenter _renameDialog;
        private RectTransform _renameCardBorder;
        private TMP_Text _renameTitle;
        private TMP_Text _renameHint;
        private TMP_InputField _renameInput;
        private Action<string> _renameConfirmCallback;

        // Folder Picker dialog
        private DesktopDialogPresenter _folderPickerDialog;
        private TMP_Text _folderPickerConfirmLabel;
        private TMP_Text _folderPickerTitle;
        private TMP_Text _folderPickerPathText;
        private RectTransform _folderPickerListContent;
        private readonly List<GameObject> _folderPickerRows = new();
        private readonly Dictionary<string, DesktopIconHighlight> _folderPickerRowHighlights = new(StringComparer.Ordinal);
        private string _folderPickerSelectedId;
        private Action<string> _folderPickerConfirmCallback;

        public DesktopModalDialogController(
            ComputerFileSystemStore fileSystem,
            IUIManager ui,
            DesktopThemeConfig theme,
            IAudioService audio,
            Func<TMP_FontAsset> fontProvider,
            Func<Sprite> folderSpriteProvider,
            Action hideContextMenu)
        {
            _fileSystem = fileSystem;
            _ui = ui;
            _theme = theme;
            _audio = audio;
            _fontProvider = fontProvider;
            _folderSpriteProvider = folderSpriteProvider;
            _hideContextMenu = hideContextMenu;
        }

        public void RequestFolderRename(string folderId, string name) =>
            ShowRenameDialog("重命名文件夹", name,
                value => RenameAsync(_fileSystem.RenameFolderAsync(folderId, value)).Forget());

        public void RequestFileRename(ComputerFileEntry file, string hint) =>
            ShowRenameDialog("重命名文件（可修改后缀）", file.Name,
                value => RenameAsync(_fileSystem.RenameFileAsync(file.Id, value)).Forget(),
                selectBeforeExtension: true, hintText: hint);

        public void HideRenameDialog()
        {
            var dialog = _renameDialog;
            _renameDialog = null;
            _renameConfirmCallback = null;
            dialog?.Hide();
        }

        public void ShowFolderPicker(
            string title,
            string initialFolderId,
            Action<string> onFolderSelected,
            string confirmButtonLabel = "选择此文件夹")
        {
            if (_fileSystem == null || _folderPickerDialog != null)
                return;

            _hideContextMenu?.Invoke();
            HideRenameDialog();
            _audio?.Play(DesktopAudioKeys.UiClick);
            _folderPickerDialog = _ui.Modal<DesktopDialogPresenter>()
                .With<DesktopDialogPresenter, Action<RectTransform>>(parent =>
                {
                    BuildFolderPickerUi(parent);
                    _folderPickerConfirmCallback = onFolderSelected;
                    _folderPickerTitle.text = string.IsNullOrWhiteSpace(title) ? "选择文件夹" : title;
                    _folderPickerConfirmLabel.text = string.IsNullOrWhiteSpace(confirmButtonLabel) ? "选择此文件夹" : confirmButtonLabel;
                    _folderPickerSelectedId = !string.IsNullOrEmpty(initialFolderId) && _fileSystem.FolderExists(initialFolderId)
                        ? initialFolderId : ComputerFileSystemStore.DownloadsId;
                    PopulateFolderPickerRows();
                    SelectFolderPickerItem(_folderPickerSelectedId);
                })
                .OnAfterHide(OnFolderPickerClosed)
                .OnShowFailed(OnFolderPickerClosed);
        }

        public void HideFolderPicker()
        {
            var dialog = _folderPickerDialog;
            if (dialog == null)
                return;

            OnFolderPickerClosed(dialog);
            dialog.Hide();
        }

        public void HideAll()
        {
            HideRenameDialog();
            HideFolderPicker();
        }

        private async UniTaskVoid RenameAsync(UniTask<ComputerRenameResult> operation)
        {
            string message = await operation switch
            {
                ComputerRenameResult.InvalidName => "名称不能为空，也不能使用非法字符或以句点结尾。",
                ComputerRenameResult.Unavailable => "无法更改此文件或文件夹。",
                ComputerRenameResult.SaveFailed => "名称已更改，但自动存档失败。可以通过开始菜单手动保存。",
                _ => null
            };
            if (message != null)
                AlertPresenter.Show(_ui, "重命名警告", message);
        }

        private void ShowRenameDialog(
            string title,
            string currentName,
            Action<string> onConfirmed,
            bool selectBeforeExtension = false,
            string hintText = null)
        {
            if (_renameDialog != null)
                return;

            _hideContextMenu?.Invoke();
            HideFolderPicker();
            string name = currentName ?? string.Empty;
            _renameDialog = _ui.Modal<DesktopDialogPresenter>()
                .With<DesktopDialogPresenter, Action<RectTransform>>(parent =>
                {
                    BuildRenameDialogUi(parent);
                    _renameConfirmCallback = onConfirmed;
                    _renameTitle.text = string.IsNullOrEmpty(title) ? "重命名" : title;
                    _renameInput.SetTextWithoutNotify(name);
                    bool hasHint = !string.IsNullOrEmpty(hintText);
                    _renameHint.gameObject.SetActive(hasHint);
                    _renameHint.text = hintText ?? string.Empty;
                    _renameCardBorder.sizeDelta = new Vector2(468f, hasHint ? 222f : 190f);
                })
                .OnAfterShow(dialog => FocusRenameInputAsync(dialog, name, selectBeforeExtension).Forget())
                .OnAfterHide(OnRenameDialogClosed)
                .OnShowFailed(OnRenameDialogClosed);
        }

        private async UniTaskVoid FocusRenameInputAsync(DesktopDialogPresenter dialog, string text, bool selectBeforeExtension)
        {
            await UniTask.Yield();
            if (_renameDialog != dialog || _renameInput == null)
                return;

            _renameInput.ActivateInputField();
            _renameInput.Select();
            int dot = selectBeforeExtension ? text.LastIndexOf('.') : -1;
            if (dot > 0)
            {
                _renameInput.caretPosition = dot;
                _renameInput.selectionAnchorPosition = 0;
                _renameInput.selectionFocusPosition = dot;
            }
        }

        private void OnRenameDialogClosed(DesktopDialogPresenter dialog)
        {
            if (_renameDialog != dialog)
                return;

            _renameDialog = null;
            _renameConfirmCallback = null;
        }

        private void OnFolderPickerClosed(DesktopDialogPresenter dialog)
        {
            if (_folderPickerDialog != dialog)
                return;

            _folderPickerDialog = null;
            _folderPickerConfirmCallback = null;
            _folderPickerRowHighlights.Clear();
            _folderPickerRows.Clear();
        }

        private void BuildRenameDialogUi(RectTransform parent)
        {
            var font = _fontProvider?.Invoke();
            var cardBorder = new GameObject("RenameDialogBorder", typeof(RectTransform), typeof(Image));
            cardBorder.transform.SetParent(parent, false);
            _renameCardBorder = cardBorder.GetComponent<RectTransform>();
            _renameCardBorder.anchorMin = new Vector2(0.5f, 0.5f);
            _renameCardBorder.anchorMax = new Vector2(0.5f, 0.5f);
            _renameCardBorder.pivot = new Vector2(0.5f, 0.5f);
            _renameCardBorder.anchoredPosition = Vector2.zero;
            _renameCardBorder.sizeDelta = new Vector2(468f, 190f);
            var cbImg = cardBorder.GetComponent<Image>();
            if (_theme != null)
            {
                _theme.ApplyRoundedFill(cbImg, _theme.BorderColor, _theme.PanelCornerMultiplier);
                _theme.AttachSoftShadow(cardBorder.transform, spread: 18f, offset: new Vector2(0f, -5f), rounded: true, alphaScale: 1f);
            }
            else
            {
                cbImg.color = BorderColor;
            }

            var card = new GameObject("RenameDialog", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(cardBorder.transform, false);
            var cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = Vector2.zero;
            cardRect.anchorMax = Vector2.one;
            cardRect.offsetMin = new Vector2(1.5f, 1.5f);
            cardRect.offsetMax = new Vector2(-1.5f, -1.5f);
            var cardImg = card.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(cardImg, _theme.SurfacePanel, _theme.PanelCornerMultiplier);
            else
                cardImg.color = Color.white;

            var header = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(card.transform, false);
            var headerRect = header.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 44f);
            header.GetComponent<Image>().color = AccentBg;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(header.transform, false);
            var titleRect = titleGo.GetComponent<RectTransform>();
            titleRect.anchorMin = Vector2.zero;
            titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = new Vector2(18f, 0f);
            titleRect.offsetMax = new Vector2(-18f, 0f);
            _renameTitle = titleGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _renameTitle, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _renameTitle.text = "重命名";

            var inputBorder = new GameObject("InputBorder", typeof(RectTransform), typeof(Image));
            inputBorder.transform.SetParent(card.transform, false);
            var ibRect = inputBorder.GetComponent<RectTransform>();
            ibRect.anchorMin = new Vector2(0f, 1f);
            ibRect.anchorMax = new Vector2(1f, 1f);
            ibRect.pivot = new Vector2(0.5f, 1f);
            ibRect.anchoredPosition = new Vector2(0f, -60f);
            ibRect.sizeDelta = new Vector2(-40f, 44f);
            inputBorder.GetComponent<Image>().color = BorderColor;

            var inputGo = new GameObject("RenameInput", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputGo.transform.SetParent(inputBorder.transform, false);
            var inRect = inputGo.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(1.5f, 1.5f);
            inRect.offsetMax = new Vector2(-1.5f, -1.5f);
            var inputBg = inputGo.GetComponent<Image>();
            inputBg.color = Color.white;

            var viewportGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            viewportGo.transform.SetParent(inputGo.transform, false);
            var vpRect = viewportGo.GetComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = new Vector2(12f, 4f);
            vpRect.offsetMax = new Vector2(-12f, -4f);

            var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TextMeshProUGUI));
            phGo.transform.SetParent(viewportGo.transform, false);
            var phRect = phGo.GetComponent<RectTransform>();
            phRect.anchorMin = Vector2.zero;
            phRect.anchorMax = Vector2.one;
            phRect.offsetMin = Vector2.zero;
            phRect.offsetMax = Vector2.zero;
            var phTmp = phGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, phTmp, 21f, TextMuted, TextAlignmentOptions.MidlineLeft);
            phTmp.text = "请输入新名称";

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(viewportGo.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            var txtTmp = txtGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, txtTmp, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft);

            _renameInput = inputGo.GetComponent<TMP_InputField>();
            inputGo.AddComponent<DesktopTextInput>();
            _renameInput.targetGraphic = inputBg;
            _renameInput.textViewport = vpRect;
            _renameInput.textComponent = txtTmp;
            _renameInput.placeholder = phTmp;
            if (font != null)
                _renameInput.fontAsset = font;
            _renameInput.characterLimit = 48;
            _renameInput.caretColor = TextPrimary;
            _renameInput.customCaretColor = true;
            _renameInput.selectionColor = new Color(0.70f, 0.85f, 0.96f, 0.65f);
            _renameInput.onSubmit.AddListener(_ => SubmitRename());

            var hintGo = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
            hintGo.transform.SetParent(card.transform, false);
            var hintRect = hintGo.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0f, 1f);
            hintRect.anchorMax = new Vector2(1f, 1f);
            hintRect.pivot = new Vector2(0.5f, 1f);
            hintRect.anchoredPosition = new Vector2(0f, -112f);
            hintRect.sizeDelta = new Vector2(-40f, 38f);
            _renameHint = hintGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _renameHint, 16f, TextMuted, TextAlignmentOptions.TopLeft);
            _renameHint.textWrappingMode = TextWrappingModes.Normal;
            _renameHint.raycastTarget = false;
            hintGo.SetActive(false);

            var cancelBtn = CreateDialogButton(card.transform, "CancelButton", "取消", TextPrimary, AccentBg, AccentHover);
            var cancelRect = cancelBtn.GetComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(1f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0f);
            cancelRect.pivot = new Vector2(1f, 0f);
            cancelRect.anchoredPosition = new Vector2(-132f, 16f);
            cancelRect.sizeDelta = new Vector2(96f, 38f);
            cancelBtn.onClick.AddListener(HideRenameDialog);

            var confirmBtn = CreateDialogButton(card.transform, "ConfirmButton", "确定", Color.white, NavyBg, new Color(0.16f, 0.28f, 0.42f, 1f));
            var confirmRect = confirmBtn.GetComponent<RectTransform>();
            confirmRect.anchorMin = new Vector2(1f, 0f);
            confirmRect.anchorMax = new Vector2(1f, 0f);
            confirmRect.pivot = new Vector2(1f, 0f);
            confirmRect.anchoredPosition = new Vector2(-20f, 16f);
            confirmRect.sizeDelta = new Vector2(96f, 38f);
            confirmBtn.onClick.AddListener(SubmitRename);
        }

        private Button CreateDialogButton(Transform parent, string name, string text, Color textColor, Color normalBg, Color hoverBg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(img, Color.white, _theme.ButtonCornerMultiplier);
            else
                img.color = Color.white;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = normalBg,
                highlightedColor = hoverBg,
                pressedColor = hoverBg,
                selectedColor = hoverBg,
                disabledColor = normalBg,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var r = txtGo.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(_fontProvider?.Invoke(), tmp, 19f, textColor, TextAlignmentOptions.Center);
            tmp.text = text;
            tmp.raycastTarget = false;
            return btn;
        }

        private void SubmitRename()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            var cb = _renameConfirmCallback;
            string value = _renameInput != null ? _renameInput.text : string.Empty;
            HideRenameDialog();
            cb?.Invoke(value);
        }

        private void BuildFolderPickerUi(RectTransform parent)
        {
            var font = _fontProvider?.Invoke();
            var borderGo = new GameObject("FolderPickerBorder", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(parent, false);
            var borderRect = borderGo.GetComponent<RectTransform>();
            borderRect.anchorMin = new Vector2(0.5f, 0.5f);
            borderRect.anchorMax = new Vector2(0.5f, 0.5f);
            borderRect.pivot = new Vector2(0.5f, 0.5f);
            borderRect.sizeDelta = new Vector2(460f, 420f);
            borderGo.GetComponent<Image>().color = BorderColor;
            _theme?.AttachSoftShadow(borderGo.transform, spread: 12f, offset: new Vector2(0f, -3f), rounded: false);

            var cardGo = new GameObject("FolderPickerCard", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(borderGo.transform, false);
            var cardRect = cardGo.GetComponent<RectTransform>();
            cardRect.anchorMin = Vector2.zero;
            cardRect.anchorMax = Vector2.one;
            cardRect.offsetMin = new Vector2(1.5f, 1.5f);
            cardRect.offsetMax = new Vector2(-1.5f, -1.5f);
            cardGo.GetComponent<Image>().color = AeroTheme.WindowBody;

            // Header
            var headerGo = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(cardGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0f, 48f);
            headerGo.GetComponent<Image>().color = AeroTheme.WindowBody;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(headerGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = Vector2.zero;
            tRect.anchorMax = Vector2.one;
            tRect.offsetMin = new Vector2(18f, 0f);
            tRect.offsetMax = new Vector2(-18f, 0f);
            _folderPickerTitle = titleGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _folderPickerTitle, 18f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _folderPickerTitle.overflowMode = TextOverflowModes.Truncate;
            _folderPickerTitle.text = "选择文件夹";

            // Current Path readout bar
            var pathBar = new GameObject("PathBar", typeof(RectTransform), typeof(Image));
            pathBar.transform.SetParent(cardGo.transform, false);
            var pRect = pathBar.GetComponent<RectTransform>();
            pRect.anchorMin = new Vector2(0f, 1f);
            pRect.anchorMax = new Vector2(1f, 1f);
            pRect.pivot = new Vector2(0.5f, 1f);
            pRect.anchoredPosition = new Vector2(0f, -56f);
            pRect.sizeDelta = new Vector2(-28f, 34f);
            pathBar.GetComponent<Image>().color = AeroTheme.PanelBg;

            var pathTxtGo = new GameObject("PathText", typeof(RectTransform), typeof(TextMeshProUGUI));
            pathTxtGo.transform.SetParent(pathBar.transform, false);
            var ptRect = pathTxtGo.GetComponent<RectTransform>();
            ptRect.anchorMin = Vector2.zero;
            ptRect.anchorMax = Vector2.one;
            ptRect.offsetMin = new Vector2(12f, 0f);
            ptRect.offsetMax = new Vector2(-12f, 0f);
            _folderPickerPathText = pathTxtGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(font, _folderPickerPathText, 14f, TextMuted, TextAlignmentOptions.MidlineLeft);
            _folderPickerPathText.overflowMode = TextOverflowModes.Truncate;
            _folderPickerPathText.raycastTarget = false;

            // Scrollable Folder Tree List
            var scrollGo = new GameObject("FolderScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            scrollGo.transform.SetParent(cardGo.transform, false);
            var scRect = scrollGo.GetComponent<RectTransform>();
            scRect.anchorMin = Vector2.zero;
            scRect.anchorMax = Vector2.one;
            scRect.offsetMin = new Vector2(14f, 64f);
            scRect.offsetMax = new Vector2(-14f, -100f);
            scrollGo.GetComponent<Image>().color = AeroTheme.PanelBg;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            _folderPickerListContent = contentGo.GetComponent<RectTransform>();
            _folderPickerListContent.anchorMin = new Vector2(0f, 1f);
            _folderPickerListContent.anchorMax = new Vector2(1f, 1f);
            _folderPickerListContent.pivot = new Vector2(0.5f, 1f);
            _folderPickerListContent.anchoredPosition = Vector2.zero;
            _folderPickerListContent.sizeDelta = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = _folderPickerListContent;
            scroll.viewport = scRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            // Footer buttons
            var cancelBtn = CreateDialogButton(
                cardGo.transform,
                "CancelButton",
                "取消",
                TextPrimary,
                AeroTheme.ButtonBottom,
                AeroTheme.PressedBg);
            var cancelRect = cancelBtn.GetComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(1f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0f);
            cancelRect.pivot = new Vector2(1f, 0f);
            cancelRect.anchoredPosition = new Vector2(-156f, 14f);
            cancelRect.sizeDelta = new Vector2(92f, 36f);
            cancelBtn.onClick.AddListener(HideFolderPicker);

            var confirmBtn = CreateDialogButton(
                cardGo.transform,
                "ConfirmButton",
                "选择此文件夹",
                Color.white,
                AeroTheme.Accent,
                AeroTheme.AccentHover);
            var confirmRect = confirmBtn.GetComponent<RectTransform>();
            confirmRect.anchorMin = new Vector2(1f, 0f);
            confirmRect.anchorMax = new Vector2(1f, 0f);
            confirmRect.pivot = new Vector2(1f, 0f);
            confirmRect.anchoredPosition = new Vector2(-16f, 14f);
            confirmRect.sizeDelta = new Vector2(130f, 36f);
            _folderPickerConfirmLabel = confirmBtn.GetComponentInChildren<TMP_Text>();
            confirmBtn.onClick.AddListener(SubmitFolderPicker);
        }

        private void PopulateFolderPickerRows()
        {
            ClearFolderPickerRows();
            if (_fileSystem == null || _folderPickerListContent == null)
                return;

            var font = _fontProvider?.Invoke();
            var folderSprite = _folderSpriteProvider?.Invoke();
            var folders = _fileSystem.GetAllFoldersHierarchical();
            for (int i = 0; i < folders.Count; i++)
            {
                var (folder, depth) = folders[i];
                var rowGo = new GameObject("FolderRow_" + folder.Id, typeof(RectTransform), typeof(Image),
                    typeof(LayoutElement), typeof(FolderIconPointerHandler), typeof(DesktopIconHighlight));
                rowGo.transform.SetParent(_folderPickerListContent, false);

                var le = rowGo.GetComponent<LayoutElement>();
                le.minHeight = 36f;
                le.preferredHeight = 36f;

                var highlight = rowGo.GetComponent<DesktopIconHighlight>();
                highlight.Configure(rowGo.GetComponent<Image>(), onLightSurface: true);
                _folderPickerRowHighlights[folder.Id] = highlight;

                float indent = 12f + depth * 22f;

                if (folderSprite != null)
                {
                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(rowGo.transform, false);
                    var iRect = iconGo.GetComponent<RectTransform>();
                    iRect.anchorMin = new Vector2(0f, 0.5f);
                    iRect.anchorMax = new Vector2(0f, 0.5f);
                    iRect.pivot = new Vector2(0f, 0.5f);
                    iRect.anchoredPosition = new Vector2(indent, 0f);
                    iRect.sizeDelta = new Vector2(20f, 20f);
                    var iImg = iconGo.GetComponent<Image>();
                    iImg.sprite = folderSprite;
                    iImg.preserveAspect = true;
                    iImg.raycastTarget = false;
                }

                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(rowGo.transform, false);
                var lRect = labelGo.GetComponent<RectTransform>();
                lRect.anchorMin = Vector2.zero;
                lRect.anchorMax = Vector2.one;
                lRect.offsetMin = new Vector2(indent + 28f, 0f);
                lRect.offsetMax = new Vector2(-12f, 0f);
                var lTmp = labelGo.GetComponent<TextMeshProUGUI>();
                DesktopOsOverlayHost.ApplyFont(font, lTmp, 15.5f, TextPrimary, TextAlignmentOptions.MidlineLeft);
                lTmp.overflowMode = TextOverflowModes.Truncate;
                lTmp.text = folder.Name;
                lTmp.raycastTarget = false;

                var pointer = rowGo.GetComponent<FolderIconPointerHandler>();
                pointer.CanDrag = false;
                string capturedId = folder.Id;
                pointer.LeftClicked += () =>
                {
                    _audio?.Play(DesktopAudioKeys.UiClick);
                    SelectFolderPickerItem(capturedId);
                };
                pointer.DoubleClicked += () =>
                {
                    SelectFolderPickerItem(capturedId);
                    SubmitFolderPicker();
                };

                _folderPickerRows.Add(rowGo);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(_folderPickerListContent);
        }

        private void SelectFolderPickerItem(string folderId)
        {
            _folderPickerSelectedId = folderId;
            foreach (var kv in _folderPickerRowHighlights)
            {
                if (kv.Value != null)
                    kv.Value.SetSelected(string.Equals(kv.Key, folderId, StringComparison.Ordinal));
            }

            if (_folderPickerPathText != null && _fileSystem != null)
                _folderPickerPathText.text = "路径：" + _fileSystem.GetDisplayPath(folderId);
        }

        private void SubmitFolderPicker()
        {
            _audio?.Play(DesktopAudioKeys.UiClick);
            var cb = _folderPickerConfirmCallback;
            string selected = _folderPickerSelectedId;
            HideFolderPicker();
            if (!string.IsNullOrEmpty(selected))
                cb?.Invoke(selected);
        }

        private void ClearFolderPickerRows()
        {
            _folderPickerRowHighlights.Clear();
            for (int i = 0; i < _folderPickerRows.Count; i++)
            {
                if (_folderPickerRows[i] != null)
                {
                    _folderPickerRows[i].SetActive(false);
                    _folderPickerRows[i].transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(_folderPickerRows[i]);
                }
            }
            _folderPickerRows.Clear();
        }
    }
}
