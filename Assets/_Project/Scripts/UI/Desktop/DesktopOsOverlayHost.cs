using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WWAudio;
using WWCraft;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    public enum DraggedItemKind
    {
        Folder,
        File
    }

    /// <summary>
    /// Scoped Desktop OS overlay coordinator for shared right-click context menus,
    /// rename dialogs (with DesktopExplorer-style pre-extension selection), and cross-window
    /// drag-and-drop for both folders and files between Desktop and My Computer.
    /// </summary>
    public sealed class DesktopOsOverlayHost : IDisposable
    {
        private sealed class EscapeWatcher : MonoBehaviour
        {
            public Action EscapePressed;

            private void Update()
            {
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                    EscapePressed?.Invoke();
            }
        }

        private static readonly Color TextPrimary = AeroTheme.TextPrimary;
        private static readonly Color TextMuted = AeroTheme.TextMuted;
        private static readonly Color MenuHover = AeroTheme.HoverBg;
        private static readonly Color MenuPressed = AeroTheme.PressedBg;
        private static readonly Color DangerText = new(0.700f, 0.165f, 0.165f, 1f);
        private static readonly Color DangerHover = new(0.988f, 0.915f, 0.915f, 1f);
        private static readonly Color BorderColor = AeroTheme.Divider;
        private static readonly Color AccentBg = AeroTheme.AccentSoft;
        private static readonly Color AccentHover = AeroTheme.SelectionBorder;
        private static readonly Color NavyBg = AeroTheme.Accent;

        private readonly ComputerFileSystemStore _fileSystem;
        private readonly CraftDatabase _craftDatabase;
        private readonly CraftService _craftService;
        private readonly DesktopThemeConfig _theme;
        private readonly IAudioService _audio;
        private readonly DesktopMediaCatalog _mediaCatalog;
        private readonly IUIManager _ui;
        private readonly List<RaycastResult> _raycastBuffer = new();
        private readonly List<GameObject> _menuButtons = new();

        private Canvas _rootCanvas;
        private DesktopView _desktopView;
        private RectTransform _overlayRoot;
        private DesktopNotificationStack _notificationStack;
        private TMP_FontAsset _font;
        private Sprite _folderSprite;
        private Sprite _fileSprite;
        private Func<Vector2, (int col, int row, int maxCols, int maxRows)> _desktopGridMapper;
        private Func<string, Sprite> _fallbackImageResolver;
        private readonly List<Func<string, Sprite>> _extraImageResolvers = new();
        private readonly Dictionary<string, Sprite> _runtimeSprites = new(StringComparer.OrdinalIgnoreCase);
        private Action<string> _toastNotifier;
        private Action<string> _openTextFileHandler;
        private Action<string> _openImageFileHandler;
        private Action<string> _openVideoFileHandler;
        private Action<string> _openFolderHandler;
        private Func<Vector2, bool> _petHitTester;
        private Func<bool> _isPetSummonedProvider;
        private Action<string> _onArchiveFedToPet;
        private Action<string, DraggedItemKind> _onNonArchiveRejectedByPet;

        // Context menu
        private GameObject _contextBackdrop;
        private RectTransform _contextPanel;
        private RectTransform _contextContent;

        // Rename dialog
        private GameObject _renameBackdrop;
        private RectTransform _renameCardBorder;
        private TMP_Text _renameTitle;
        private TMP_Text _renameHint;
        private TMP_InputField _renameInput;
        private Action<string> _renameConfirmCallback;

        // Reusable OS Folder Picker dialog (for Gallery, Video Player, Browser Downloads, etc.)
        private GameObject _folderPickerBackdrop;
        private TMP_Text _folderPickerTitle;
        private TMP_Text _folderPickerPathText;
        private RectTransform _folderPickerListContent;
        private readonly List<GameObject> _folderPickerRows = new();
        private readonly Dictionary<string, Image> _folderPickerRowBgs = new(StringComparer.Ordinal);
        private string _folderPickerSelectedId;
        private Action<string> _folderPickerConfirmCallback;

        // Drag ghost
        private GameObject _dragGhost;
        private RectTransform _dragGhostRect;
        private Image _dragGhostBg;
        private Image _dragGhostIcon;
        private TMP_Text _dragGhostLabel;
        private GameObject _dragGhostHintPill;
        private Image _dragGhostHintBg;
        private TMP_Text _dragGhostHintText;
        private string _draggingItemId;
        private DraggedItemKind _draggingKind;
        private ComputerFileKind _draggingFileKind;
        private FolderDropTarget _hoveredDropTarget;

        public Sprite FolderSprite => _folderSprite;
        public Sprite FileSprite => _fileSprite;
        public TMP_FontAsset Font => _font;
        public CraftDatabase CraftDatabase => _craftDatabase;
        public CraftService CraftService => _craftService;
        public DesktopThemeConfig Theme => _theme;
        public IAudioService Audio => _audio;
        public DesktopMediaCatalog MediaCatalog => _mediaCatalog;
        public bool IsPetSummoned => _isPetSummonedProvider != null && _isPetSummonedProvider();

        public DesktopOsOverlayHost(
            ComputerFileSystemStore fileSystem,
            IUIManager ui,
            CraftDatabase craftDatabase = null,
            CraftService craftService = null,
            DesktopThemeConfig theme = null,
            IAudioService audio = null,
            DesktopMediaCatalog mediaCatalog = null)
        {
            _fileSystem = fileSystem;
            _ui = ui;
            _craftDatabase = craftDatabase;
            _craftService = craftService ?? (craftDatabase != null ? new CraftService(craftDatabase) : null);
            _theme = theme;
            _audio = audio;
            _mediaCatalog = mediaCatalog;
        }

        public void SetVisualDefaults(TMP_FontAsset font, Sprite folderSprite, Transform canvasHint, Sprite fileSprite = null)
        {
            if (font != null)
            {
                _font = font;
                _notificationStack?.SetFont(font);
            }
            if (folderSprite != null)
                _folderSprite = folderSprite;
            if (fileSprite != null)
                _fileSprite = fileSprite;
            if (canvasHint != null)
            {
                _rootCanvas ??= canvasHint.GetComponentInParent<Canvas>()?.rootCanvas;
                if (canvasHint.TryGetComponent<DesktopView>(out var desktopView))
                    _desktopView = desktopView;
            }
        }

        public void RegisterDesktopGridMapper(Func<Vector2, (int col, int row, int maxCols, int maxRows)> mapper)
        {
            _desktopGridMapper = mapper;
        }

        public void RegisterImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null)
                _fallbackImageResolver = resolver;
        }

        public void AddImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null && !_extraImageResolvers.Contains(resolver))
                _extraImageResolvers.Add(resolver);
        }

        public void RemoveImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null)
                _extraImageResolvers.Remove(resolver);
        }

        public void RegisterRuntimeSprite(string imageKey, Sprite sprite)
        {
            if (!string.IsNullOrWhiteSpace(imageKey) && sprite != null)
                _runtimeSprites[imageKey] = sprite;
        }

        public void RegisterFolderOpener(Action<string> openFolder)
        {
            _openFolderHandler = openFolder;
        }

        public bool OpenFolder(string folderId)
        {
            if (_openFolderHandler == null)
                return false;
            HideContextMenu();
            _openFolderHandler(string.IsNullOrEmpty(folderId) ? ComputerFileSystemStore.RootId : folderId);
            return true;
        }

        public void RegisterToastNotifier(Action<string> toastNotifier)
        {
            _toastNotifier = toastNotifier;
        }

        public void RegisterFileWindowOpeners(Action<string> openTextFile, Action<string> openImageFile, Action<string> openVideoFile = null)
        {
            _openTextFileHandler = openTextFile;
            _openImageFileHandler = openImageFile;
            _openVideoFileHandler = openVideoFile;
        }

        public void RegisterPetFeedHandlers(
            Func<bool> isPetSummonedProvider,
            Func<Vector2, bool> petHitTester,
            Action<string> onArchiveFedToPet,
            Action<string, DraggedItemKind> onNonArchiveRejectedByPet)
        {
            _isPetSummonedProvider = isPetSummonedProvider;
            _petHitTester = petHitTester;
            _onArchiveFedToPet = onArchiveFedToPet;
            _onNonArchiveRejectedByPet = onNonArchiveRejectedByPet;
        }

        public void NotifyToast(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            Notify("桌面通知", message, DesktopNotificationKind.Info);
        }

        public void Notify(
            string title,
            string message,
            DesktopNotificationKind kind = DesktopNotificationKind.Info,
            Action onClicked = null,
            string actionHint = null,
            float duration = 3.2f,
            bool playSound = true)
        {
            if (string.IsNullOrEmpty(message))
                return;

            if (EnsureOverlayBuilt() && _notificationStack != null)
            {
                _overlayRoot.SetAsLastSibling();
                _notificationStack.Show(title, message, kind, onClicked, actionHint, duration, playSound);
                return;
            }

            _toastNotifier?.Invoke(message);
        }

        public Sprite ResolveImageSprite(string imageKey)
        {
            if (string.IsNullOrEmpty(imageKey))
                return null;
            if (_runtimeSprites.TryGetValue(imageKey, out var cached) && cached != null)
                return cached;
            if (_mediaCatalog != null)
            {
                Sprite catSprite = _mediaCatalog.ResolveImage(imageKey);
                if (catSprite != null)
                    return catSprite;
            }
            Sprite s = DesktopCraftHelper.ResolveImageSprite(_craftDatabase, imageKey);
            if (s != null)
                return s;
            for (int i = 0; i < _extraImageResolvers.Count; i++)
            {
                Sprite resolved = _extraImageResolvers[i]?.Invoke(imageKey);
                if (resolved != null)
                    return resolved;
            }
            return _fallbackImageResolver?.Invoke(imageKey);
        }

        public bool TryResolveVideo(string videoKey, out MediaVideoEntry entry)
        {
            if (_mediaCatalog != null && _mediaCatalog.TryGetVideo(videoKey, out entry))
                return true;
            entry = default;
            return false;
        }

        public DesktopFileVisualStyle ResolveFileVisualStyle(ComputerFileEntry file)
        {
            return DesktopCraftHelper.ResolveVisualStyle(_craftDatabase, file);
        }

        /// <summary>
        /// Saves text content and runs NormalizedExact (or configured) compilation against CraftDatabase materials.
        /// Grants a stable MaterialId & glowing visual style on match, or reverts to plain .txt if broken.
        /// </summary>
        public async UniTask<bool> SaveAndCompileTextFileAsync(string fileId, string newText)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(fileId))
                return false;

            bool hadFile = _fileSystem.TryGetFile(fileId, out var prevFile);
            string prevRuleId = hadFile ? prevFile.CompiledRuleId : string.Empty;

            if (_craftDatabase != null && hadFile && prevFile.Kind == ComputerFileKind.Text)
            {
                if (DesktopCraftHelper.TryCompileText(_craftDatabase, newText, out var matchedMat, out var matchedPayload))
                {
                    bool saved = await _fileSystem.UpdateFileTextAsync(
                        fileId,
                        newText,
                        applyCompilationResult: true,
                        compiledMaterialId: matchedMat.Id,
                        compiledRuleId: matchedMat.Id);

                    if (saved)
                    {
                        string display = string.IsNullOrWhiteSpace(matchedMat.DisplayName) ? matchedMat.Id : matchedMat.DisplayName;
                        string toast = string.IsNullOrWhiteSpace(matchedPayload.CompileSuccessToast)
                            ? $"✦ 代码校验通过！已转化为特殊脚本「{display}」"
                            : matchedPayload.CompileSuccessToast.Replace("{name}", display);
                        Notify("脚本校验通过", toast, DesktopNotificationKind.Success);
                    }
                    return saved;
                }

                bool reverted = await _fileSystem.UpdateFileTextAsync(
                    fileId,
                    newText,
                    applyCompilationResult: true,
                    compiledMaterialId: string.Empty,
                    compiledRuleId: string.Empty);

                if (reverted && !string.IsNullOrEmpty(prevRuleId))
                    NotifyToast($"已保存「{prevFile.Name}」，代码已变更，恢复为普通 .txt");
                return reverted;
            }

            return await _fileSystem.UpdateFileTextAsync(fileId, newText);
        }

        public bool TryOpenMinimalFile(ComputerFileEntry file)
        {
            if (file.Kind == ComputerFileKind.Text && _openTextFileHandler != null)
            {
                HideContextMenu();
                _openTextFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Image && _openImageFileHandler != null)
            {
                HideContextMenu();
                _openImageFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Video && _openVideoFileHandler != null)
            {
                HideContextMenu();
                _openVideoFileHandler(file.Id);
                return true;
            }

            if (file.Kind == ComputerFileKind.Archive)
            {
                HideContextMenu();
                string detail = string.IsNullOrWhiteSpace(file.PackSummary) ? "已打包的压缩包" : file.PackSummary;
                NotifyToast($"压缩包「{file.Name}」（{detail}）— 拖到桌宠薇薇安身上即可投喂");
                return true;
            }

            if (file.Kind == ComputerFileKind.Model || file.Kind == ComputerFileKind.Action)
            {
                HideContextMenu();
                string kindName = ComputerFileExtensions.GetKindDisplayName(file.Kind);
                string matInfo = string.IsNullOrEmpty(file.MaterialId) ? string.Empty : $" [{file.MaterialId}]";
                NotifyToast($"{kindName}「{file.Name}」{matInfo} — 可放入文件夹参与打包");
                return true;
            }

            return false;
        }

        public void FeedArchiveById(string fileId)
        {
            if (string.IsNullOrEmpty(fileId))
                return;
            _onArchiveFedToPet?.Invoke(fileId);
        }

        public void PackFolder(ComputerFolderEntry folder, Vector2? desktopHintScreenPos = null)
        {
            PackFolderAsync(folder, desktopHintScreenPos).Forget();
        }

        private async UniTaskVoid PackFolderAsync(ComputerFolderEntry folder, Vector2? desktopHintScreenPos)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(folder.Id))
                return;

            var childFiles = _fileSystem.GetChildFiles(folder.Id);
            if (_craftService == null || _craftDatabase == null)
            {
                AlertPresenter.Show(_ui, "压缩失败", "当前没有可用的压缩配方。");
                return;
            }

            if (childFiles == null || childFiles.Count == 0)
            {
                AlertPresenter.Show(_ui, "不满足压缩条件", $"「{folder.Name}」是空文件夹，请先放入所需素材。");
                return;
            }

            var entries = new List<CraftEntry>(childFiles.Count);
            for (int i = 0; i < childFiles.Count; i++)
                entries.Add(DesktopCraftHelper.BuildCraftEntry(_craftDatabase, childFiles[i]));

            var exec = _craftService.TryCraftManual(entries);
            if (!exec.Success || exec.Recipe == null)
            {
                string reason = string.IsNullOrWhiteSpace(exec.FailureReason) ? "请检查文件夹中的素材。" : exec.FailureReason;
                AlertPresenter.Show(_ui, "不满足压缩条件", $"无法压缩「{folder.Name}」。{reason}");
                return;
            }

            var payload = exec.Recipe.GetPayload<DesktopPackRecipePayload>();
            string targetParentId = string.IsNullOrEmpty(folder.ParentId) || folder.Id == ComputerFileSystemStore.DesktopId
                ? ComputerFileSystemStore.DesktopId
                : folder.ParentId;

            string desiredBaseName = payload != null && !string.IsNullOrWhiteSpace(payload.OutputBaseName)
                ? payload.OutputBaseName.Trim()
                : folder.Name;

            string recipeId = exec.Recipe.Id ?? string.Empty;
            string recipeLabel = !string.IsNullOrWhiteSpace(exec.Recipe.DisplayName)
                ? exec.Recipe.DisplayName
                : "打包压缩包";

            var matchedNames = new List<string>();
            if (exec.Match?.MatchedSlices != null)
            {
                for (int i = 0; i < exec.Match.MatchedSlices.Count; i++)
                {
                    if (exec.Match.MatchedSlices[i].EntryPayload is ComputerFileEntry f)
                        matchedNames.Add(f.Name);
                    else
                        matchedNames.Add(exec.Match.MatchedSlices[i].EntryId);
                }
            }
            string summary = matchedNames.Count > 0
                ? "包含：" + string.Join(" + ", matchedNames)
                : recipeLabel;

            int desiredCol = folder.DesktopColumn >= 0 ? folder.DesktopColumn + 1 : 1;
            int desiredRow = folder.DesktopRow >= 0 ? folder.DesktopRow : 0;
            int maxCols = 12;
            int maxRows = 7;
            if (targetParentId == ComputerFileSystemStore.DesktopId && desktopHintScreenPos.HasValue && _desktopGridMapper != null)
            {
                (desiredCol, desiredRow, maxCols, maxRows) = _desktopGridMapper(desktopHintScreenPos.Value);
            }

            string consumeFolderId = payload != null && payload.ConsumeSourceFolder && !folder.IsBuiltIn
                ? folder.Id
                : null;

            var created = await _fileSystem.CreateArchiveAsync(
                targetParentId,
                desiredBaseName,
                recipeId,
                summary,
                recipeLabel,
                desiredCol,
                desiredRow,
                maxCols,
                maxRows,
                consumeFolderId);

            if (created != null && string.IsNullOrEmpty(consumeFolderId) && exec.Match?.MatchedSlices != null)
            {
                for (int i = 0; i < exec.Match.MatchedSlices.Count; i++)
                {
                    var slice = exec.Match.MatchedSlices[i];
                    if (slice.Consume && !string.IsNullOrEmpty(slice.InstanceKey))
                        await _fileSystem.DeleteFileAsync(slice.InstanceKey);
                }
            }

            if (created != null)
                Notify("打包完成", $"已打包为「{created.FullName}」，可拖给桌宠薇薇安！", DesktopNotificationKind.Success);
            else
                AlertPresenter.Show(_ui, "压缩失败", "无法创建压缩包，请重试。");
        }

        public void Dispose()
        {
            ClearHoveredTarget();
            _draggingItemId = null;
            if (_overlayRoot != null)
                UnityEngine.Object.Destroy(_overlayRoot.gameObject);
            _overlayRoot = null;
            _rootCanvas = null;
            _desktopGridMapper = null;
            _petHitTester = null;
            _isPetSummonedProvider = null;
            _onArchiveFedToPet = null;
            _onNonArchiveRejectedByPet = null;
            _openTextFileHandler = null;
            _openImageFileHandler = null;
            _toastNotifier = null;
        }

        public void ShowContextMenu(Vector2 screenPosition, params OsContextMenuOption[] options)
        {
            if (options == null || options.Length == 0)
                return;

            if (!EnsureOverlayBuilt())
                return;

            HideRenameDialog();
            ClearMenuButtons();

            const float itemHeight = 36f;
            const float itemSpacing = 2f;
            const float vlgPad = 5f;
            const float borderSize = 1.5f;
            const float labelPadX = 14f;
            const float minPanelW = 188f;
            const float maxPanelW = 320f;

            float maxLabelWidth = 0f;
            for (int i = 0; i < options.Length; i++)
            {
                var opt = options[i];
                var btn = CreateMenuButton(opt.Label, opt.IsDanger, itemHeight, labelPadX, out var labelTmp);
                if (labelTmp != null)
                {
                    Vector2 pref = labelTmp.GetPreferredValues(opt.Label ?? string.Empty);
                    if (pref.x > maxLabelWidth)
                        maxLabelWidth = pref.x;
                }

                var captured = opt.Callback;
                btn.onClick.AddListener(() =>
                {
                    _audio?.Play(DesktopAudioKeys.UiClick);
                    HideContextMenu();
                    captured?.Invoke();
                });
                _menuButtons.Add(btn.gameObject);
            }

            _audio?.Play(DesktopAudioKeys.UiMouseClick);

            float extraHorizontal = (borderSize + vlgPad + labelPadX) * 2f + 12f;
            float panelW = Mathf.Clamp(Mathf.Ceil(maxLabelWidth + extraHorizontal), minPanelW, maxPanelW);
            float panelH = borderSize * 2f + vlgPad * 2f + options.Length * itemHeight + Mathf.Max(0, options.Length - 1) * itemSpacing;

            _overlayRoot.SetAsLastSibling();
            _contextBackdrop.SetActive(true);
            _contextPanel.gameObject.SetActive(true);
            _contextPanel.sizeDelta = new Vector2(panelW, panelH);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_contextContent);

            var localPos = ScreenToOverlayLocal(screenPosition);
            Rect bounds = _overlayRoot.rect;
            float targetX = localPos.x + panelW > bounds.xMax - 8f ? localPos.x - panelW : localPos.x;
            float targetY = localPos.y - panelH < bounds.yMin + 8f ? localPos.y + panelH : localPos.y;
            float clampedX = Mathf.Clamp(targetX, bounds.xMin + 8f, bounds.xMax - panelW - 8f);
            float clampedY = Mathf.Clamp(targetY, bounds.yMin + panelH + 8f, bounds.yMax - 8f);
            _contextPanel.anchoredPosition = new Vector2(clampedX, clampedY);
        }

        public void HideContextMenu()
        {
            if (_contextBackdrop != null)
                _contextBackdrop.SetActive(false);
            if (_contextPanel != null)
                _contextPanel.gameObject.SetActive(false);
        }

        public void RequestFolderRename(string folderId, string name) =>
            ShowRenameDialog("重命名文件夹", name,
                value => RenameAsync(_fileSystem.RenameFolderAsync(folderId, value)).Forget());

        public void RequestFileRename(ComputerFileEntry file, string hint) =>
            ShowRenameDialog("重命名文件（可修改后缀）", file.Name,
                value => RenameAsync(_fileSystem.RenameFileAsync(file.Id, value)).Forget(),
                selectBeforeExtension: true, hintText: hint);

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
            if (!EnsureOverlayBuilt())
                return;

            HideContextMenu();
            _renameConfirmCallback = onConfirmed;
            if (_renameTitle != null)
                _renameTitle.text = string.IsNullOrEmpty(title) ? "重命名" : title;
            if (_renameInput != null)
                _renameInput.SetTextWithoutNotify(currentName ?? string.Empty);

            bool hasHint = !string.IsNullOrEmpty(hintText);
            if (_renameHint != null)
            {
                _renameHint.gameObject.SetActive(hasHint);
                _renameHint.text = hintText ?? string.Empty;
            }
            if (_renameCardBorder != null)
                _renameCardBorder.sizeDelta = new Vector2(468f, hasHint ? 222f : 190f);

            _overlayRoot.SetAsLastSibling();
            _renameBackdrop.SetActive(true);

            if (_renameInput != null)
                FocusRenameInputAsync(currentName ?? string.Empty, selectBeforeExtension).Forget();
        }

        private async UniTaskVoid FocusRenameInputAsync(string text, bool selectBeforeExtension)
        {
            await UniTask.Yield();
            if (_renameInput == null || _renameBackdrop == null || !_renameBackdrop.activeSelf)
                return;

            _renameInput.ActivateInputField();
            _renameInput.Select();

            if (selectBeforeExtension)
            {
                int dot = text.LastIndexOf('.');
                if (dot > 0)
                {
                    _renameInput.selectionAnchorPosition = 0;
                    _renameInput.selectionFocusPosition = dot;
                    _renameInput.caretPosition = dot;
                }
            }
        }

        public void HideRenameDialog()
        {
            _renameConfirmCallback = null;
            if (_renameBackdrop != null)
                _renameBackdrop.SetActive(false);
        }

        /// <summary>
        /// Opens a reusable OS-style local folder picker modal listing all folders in ComputerFileSystemStore.
        /// Shared by Photo Gallery, Video Player, Browser Downloads, and any future desktop app.
        /// </summary>
        public void ShowFolderPicker(
            string title,
            string initialFolderId,
            Action<string> onFolderSelected,
            string confirmButtonLabel = "选择此文件夹")
        {
            if (_fileSystem == null || !EnsureOverlayBuilt())
                return;

            HideContextMenu();
            HideRenameDialog();

            _folderPickerConfirmCallback = onFolderSelected;
            if (_folderPickerTitle != null)
                _folderPickerTitle.text = string.IsNullOrWhiteSpace(title) ? "选择文件夹" : title;

            var confirmLabel = _folderPickerBackdrop != null
                ? _folderPickerBackdrop.transform.Find("FolderPickerBorder/FolderPickerCard/ConfirmBtn/Label")?.GetComponent<TMP_Text>()
                : null;
            if (confirmLabel != null)
                confirmLabel.text = string.IsNullOrWhiteSpace(confirmButtonLabel) ? "选择此文件夹" : confirmButtonLabel;

            _folderPickerSelectedId = !string.IsNullOrEmpty(initialFolderId) && _fileSystem.FolderExists(initialFolderId)
                ? initialFolderId
                : ComputerFileSystemStore.DownloadsId;

            PopulateFolderPickerRows();
            SelectFolderPickerItem(_folderPickerSelectedId);

            _audio?.Play(DesktopAudioKeys.UiClick);
            _overlayRoot.SetAsLastSibling();
            _folderPickerBackdrop.SetActive(true);
        }

        public void HideFolderPicker()
        {
            _folderPickerConfirmCallback = null;
            ClearFolderPickerRows();
            if (_folderPickerBackdrop != null)
                _folderPickerBackdrop.SetActive(false);
        }

        public void BeginFolderDrag(string folderId, string displayName, Sprite iconSprite, PointerEventData eventData)
            => BeginItemDrag(DraggedItemKind.Folder, ComputerFileKind.Text, folderId, displayName, iconSprite, eventData);

        public void BeginFileDrag(string fileId, string displayName, Sprite iconSprite, PointerEventData eventData, ComputerFileKind fileKind = ComputerFileKind.Text)
            => BeginItemDrag(DraggedItemKind.File, fileKind, fileId, displayName, iconSprite, eventData);

        private void BeginItemDrag(DraggedItemKind kind, ComputerFileKind fileKind, string itemId, string displayName, Sprite iconSprite, PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(itemId) || !EnsureOverlayBuilt())
                return;

            HideContextMenu();
            _draggingKind = kind;
            _draggingFileKind = fileKind;
            _draggingItemId = itemId;

            if (_dragGhostIcon != null)
            {
                Sprite resolved = iconSprite != null
                    ? iconSprite
                    : (kind == DraggedItemKind.Folder ? _folderSprite : _fileSprite);
                _dragGhostIcon.sprite = resolved;
                Color tint = resolved != null
                    ? (kind == DraggedItemKind.File && fileKind == ComputerFileKind.Archive
                        ? new Color(1.0f, 0.92f, 0.70f, 0.92f)
                        : new Color(1f, 1f, 1f, 0.88f))
                    : new Color(0.65f, 0.82f, 0.95f, 0.88f);
                _dragGhostIcon.color = tint;
            }
            if (_dragGhostLabel != null)
                _dragGhostLabel.text = displayName ?? string.Empty;
            SetDragGhostPetHover(overPet: false);

            _overlayRoot.SetAsLastSibling();
            _dragGhost.SetActive(true);
            UpdateFolderDrag(eventData);
        }

        public void UpdateFolderDrag(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(_draggingItemId) || _dragGhostRect == null || eventData == null)
                return;

            _dragGhostRect.anchoredPosition = ScreenToOverlayLocal(eventData.position);
            bool overPet = IsPointerOverDesktopPet(eventData);
            SetDragGhostPetHover(overPet);
            if (overPet)
                ClearHoveredTarget();
            else
                UpdateHoveredDropTarget(eventData);
        }

        public void EndFolderDrag(PointerEventData eventData)
        {
            string itemId = _draggingItemId;
            DraggedItemKind kind = _draggingKind;
            ComputerFileKind fileKind = _draggingFileKind;
            _draggingItemId = null;

            SetDragGhostPetHover(overPet: false);
            if (_dragGhost != null)
                _dragGhost.SetActive(false);

            ClearHoveredTarget();

            if (string.IsNullOrEmpty(itemId) || eventData == null || _fileSystem == null)
                return;

            if (IsPointerOverDesktopPet(eventData))
            {
                if (kind == DraggedItemKind.File && fileKind == ComputerFileKind.Archive)
                    _onArchiveFedToPet?.Invoke(itemId);
                else
                    _onNonArchiveRejectedByPet?.Invoke(itemId, kind);
                return;
            }

            ResolveDropAndMove(kind, itemId, eventData);
        }

        private bool IsPointerOverDesktopPet(PointerEventData eventData)
        {
            if (eventData == null || !IsPetSummoned || _petHitTester == null)
                return false;

            if (!_petHitTester(eventData.position))
                return false;

            if (EventSystem.current != null)
            {
                _raycastBuffer.Clear();
                EventSystem.current.RaycastAll(eventData, _raycastBuffer);
                for (int i = 0; i < _raycastBuffer.Count; i++)
                {
                    var go = _raycastBuffer[i].gameObject;
                    if (go == null) continue;
                    if (go.GetComponent<PetRaycastImage>() != null)
                        return true;
                    var drop = go.GetComponentInParent<FolderDropTarget>();
                    if (drop != null && drop.Kind == FolderDropKind.WindowBackground)
                        return false;
                }
            }

            return true;
        }

        private void SetDragGhostPetHover(bool overPet)
        {
            if (_dragGhostBg != null)
            {
                if (!overPet)
                    _dragGhostBg.color = new Color(0.88f, 0.94f, 0.99f, 0.72f);
                else if (_draggingKind == DraggedItemKind.File && _draggingFileKind == ComputerFileKind.Archive)
                    _dragGhostBg.color = new Color(0.98f, 0.92f, 0.72f, 0.88f);
                else
                    _dragGhostBg.color = new Color(0.98f, 0.84f, 0.84f, 0.84f);
            }

            if (_dragGhostHintPill != null)
                _dragGhostHintPill.SetActive(overPet);

            if (overPet && _dragGhostHintBg != null && _dragGhostHintText != null)
            {
                bool isArchive = _draggingKind == DraggedItemKind.File && _draggingFileKind == ComputerFileKind.Archive;
                _dragGhostHintBg.color = isArchive
                    ? new Color(0.14f, 0.56f, 0.34f, 0.95f)
                    : new Color(0.75f, 0.22f, 0.22f, 0.95f);
                _dragGhostHintText.text = isArchive ? "松手喂给薇薇安" : "仅支持压缩包 (.zip)";

                if (isArchive)
                    DesktopCursorService.Current?.SetCursor(this, DesktopCursorKind.PetFeed, DesktopCursorService.PriorityActiveDrag + 10);
                else
                    DesktopCursorService.Current?.ClearCursor(this);
            }
            else
            {
                DesktopCursorService.Current?.ClearCursor(this);
            }
        }

        private void UpdateHoveredDropTarget(PointerEventData eventData)
        {
            var candidate = FindBestDropTarget(eventData, _draggingKind, _draggingItemId, highlightOnlyFolders: true);
            if (ReferenceEquals(candidate, _hoveredDropTarget))
                return;

            ClearHoveredTarget();
            _hoveredDropTarget = candidate;
            if (_hoveredDropTarget != null)
                _hoveredDropTarget.SetDropHighlight(true);
        }

        private void ClearHoveredTarget()
        {
            if (_hoveredDropTarget != null)
            {
                _hoveredDropTarget.SetDropHighlight(false);
                _hoveredDropTarget = null;
            }
        }

        private bool CanMoveItemTo(DraggedItemKind kind, string itemId, string targetFolderId)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(targetFolderId))
                return false;

            return kind == DraggedItemKind.Folder
                ? _fileSystem.CanMoveFolder(itemId, targetFolderId)
                : _fileSystem.CanMoveFile(itemId, targetFolderId);
        }

        private void ResolveDropAndMove(DraggedItemKind kind, string itemId, PointerEventData eventData)
        {
            var target = FindBestDropTarget(eventData, kind, itemId, highlightOnlyFolders: false);
            if (target != null && (target.Kind == FolderDropKind.Folder || target.Kind == FolderDropKind.BreadcrumbFolder))
            {
                if (CanMoveItemTo(kind, itemId, target.TargetFolderId))
                {
                    if (kind == DraggedItemKind.Folder)
                        _fileSystem.MoveFolderAsync(itemId, target.TargetFolderId).Forget();
                    else
                        _fileSystem.MoveFileAsync(itemId, target.TargetFolderId).Forget();
                }
                return;
            }

            if (target != null && target.Kind == FolderDropKind.WindowBackground)
            {
                if (CanMoveItemTo(kind, itemId, target.TargetFolderId))
                {
                    if (target.TargetFolderId == ComputerFileSystemStore.DesktopId)
                    {
                        if (kind == DraggedItemKind.Folder)
                            _fileSystem.MoveFolderAsync(itemId, ComputerFileSystemStore.DesktopId, 1, 0, 12, 7).Forget();
                        else
                            _fileSystem.MoveFileAsync(itemId, ComputerFileSystemStore.DesktopId, 1, 0, 12, 7).Forget();
                    }
                    else
                    {
                        if (kind == DraggedItemKind.Folder)
                            _fileSystem.MoveFolderAsync(itemId, target.TargetFolderId).Forget();
                        else
                            _fileSystem.MoveFileAsync(itemId, target.TargetFolderId).Forget();
                    }
                }
                return;
            }

            // Dropped outside My Computer window -> move onto Desktop at snapped grid cell
            int col = 1;
            int row = 0;
            int maxCols = 12;
            int maxRows = 7;
            if (_desktopGridMapper != null)
                (col, row, maxCols, maxRows) = _desktopGridMapper(eventData.position);

            if (kind == DraggedItemKind.Folder)
                _fileSystem.MoveFolderAsync(itemId, ComputerFileSystemStore.DesktopId, col, row, maxCols, maxRows).Forget();
            else
                _fileSystem.MoveFileAsync(itemId, ComputerFileSystemStore.DesktopId, col, row, maxCols, maxRows).Forget();
        }

        private FolderDropTarget FindBestDropTarget(
            PointerEventData eventData,
            DraggedItemKind kind,
            string draggingItemId,
            bool highlightOnlyFolders)
        {
            if (EventSystem.current == null)
                return null;

            _raycastBuffer.Clear();
            EventSystem.current.RaycastAll(eventData, _raycastBuffer);

            FolderDropTarget windowBg = null;
            for (int i = 0; i < _raycastBuffer.Count; i++)
            {
                var go = _raycastBuffer[i].gameObject;
                if (go == null)
                    continue;

                var target = go.GetComponentInParent<FolderDropTarget>();
                if (target == null)
                    continue;

                if (target.Kind == FolderDropKind.Folder || target.Kind == FolderDropKind.BreadcrumbFolder)
                {
                    if (kind == DraggedItemKind.Folder && string.Equals(target.TargetFolderId, draggingItemId, StringComparison.Ordinal))
                        continue;

                    if (CanMoveItemTo(kind, draggingItemId, target.TargetFolderId))
                        return target;
                }
                else if (!highlightOnlyFolders && target.Kind == FolderDropKind.WindowBackground)
                {
                    windowBg ??= target;
                    break;
                }
            }

            return windowBg;
        }

        private bool EnsureOverlayBuilt()
        {
            if (_overlayRoot != null)
                return true;

            if (_rootCanvas == null)
            {
                var uiRoot = UnityEngine.Object.FindFirstObjectByType<UIRoot>();
                if (uiRoot != null)
                    _rootCanvas = uiRoot.GetComponent<Canvas>();
                if (_rootCanvas == null)
                    _rootCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>()?.rootCanvas;
            }

            if (_rootCanvas == null)
                return false;

            var rootGo = new GameObject("[DesktopOsOverlay]", typeof(RectTransform), typeof(EscapeWatcher));
            var canvasRoot = _rootCanvas.GetComponent<UIRoot>();
            rootGo.transform.SetParent(canvasRoot != null ? canvasRoot.AboveOverlayLayer : _rootCanvas.transform, false);
            _overlayRoot = rootGo.GetComponent<RectTransform>();
            _overlayRoot.anchorMin = Vector2.zero;
            _overlayRoot.anchorMax = Vector2.one;
            _overlayRoot.offsetMin = Vector2.zero;
            _overlayRoot.offsetMax = Vector2.zero;

            var watcher = rootGo.GetComponent<EscapeWatcher>();
            watcher.EscapePressed = () =>
            {
                if (_desktopView != null && !_desktopView.InputEnabled)
                    return;
                HideContextMenu();
                HideRenameDialog();
                HideFolderPicker();
            };

            BuildContextMenuUi();
            BuildRenameDialogUi();
            BuildFolderPickerUi();
            BuildDragGhostUi();
            BuildNotificationStackUi();
            return true;
        }

        private void BuildNotificationStackUi()
        {
            var stackGo = new GameObject("OsNotificationStack", typeof(RectTransform), typeof(DesktopNotificationStack));
            stackGo.transform.SetParent(_overlayRoot, false);
            _notificationStack = stackGo.GetComponent<DesktopNotificationStack>();
            _notificationStack.Initialize(_theme, _audio, _font);
        }

        private void BuildContextMenuUi()
        {
            _contextBackdrop = new GameObject("ContextMenuBackdrop", typeof(RectTransform), typeof(Image), typeof(EmptyAreaRightClickHandler));
            _contextBackdrop.transform.SetParent(_overlayRoot, false);
            var bdRect = _contextBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;

            var bdImg = _contextBackdrop.GetComponent<Image>();
            bdImg.color = new Color(0f, 0f, 0f, 0f);
            bdImg.raycastTarget = true;

            var bdHandler = _contextBackdrop.GetComponent<EmptyAreaRightClickHandler>();
            bdHandler.LeftClicked += HideContextMenu;
            bdHandler.RightClicked += _ => HideContextMenu();

            var panelGo = new GameObject("ContextMenuPanel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(_overlayRoot, false);
            _contextPanel = panelGo.GetComponent<RectTransform>();
            _contextPanel.anchorMin = new Vector2(0.5f, 0.5f);
            _contextPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _contextPanel.pivot = new Vector2(0f, 1f);

            var panelImg = panelGo.GetComponent<Image>();
            Color borderCol = _theme != null ? _theme.BorderColor : BorderColor;
            Color panelBg = _theme != null ? _theme.SurfacePanel : Color.white;
            if (_theme != null)
            {
                _theme.ApplyRoundedFill(panelImg, panelBg, _theme.PanelCornerMultiplier);
                _theme.AttachSoftShadow(panelGo.transform, spread: 14f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.9f);
            }
            else
            {
                panelImg.color = borderCol;
                var shadow = panelGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.05f, 0.11f, 0.18f, 0.22f);
                shadow.effectDistance = new Vector2(3f, -4f);
            }

            if (_theme != null)
            {
                var outlineGo = new GameObject("Outline", typeof(RectTransform), typeof(Image));
                outlineGo.transform.SetParent(panelGo.transform, false);
                var oRect = outlineGo.GetComponent<RectTransform>();
                oRect.anchorMin = Vector2.zero;
                oRect.anchorMax = Vector2.one;
                oRect.offsetMin = Vector2.zero;
                oRect.offsetMax = Vector2.zero;
                var oImg = outlineGo.GetComponent<Image>();
                oImg.raycastTarget = false;
                _theme.ApplyRoundedOutline(oImg, borderCol, _theme.PanelCornerMultiplier);
            }

            var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            innerGo.transform.SetParent(panelGo.transform, false);
            _contextContent = innerGo.GetComponent<RectTransform>();
            _contextContent.anchorMin = Vector2.zero;
            _contextContent.anchorMax = Vector2.one;
            _contextContent.offsetMin = new Vector2(1.5f, 1.5f);
            _contextContent.offsetMax = new Vector2(-1.5f, -1.5f);
            var innerImg = innerGo.GetComponent<Image>();
            innerImg.color = _theme != null ? new Color(1f, 1f, 1f, 0f) : Color.white;
            innerImg.raycastTarget = false;

            var vlg = innerGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(5, 5, 5, 5);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _contextBackdrop.SetActive(false);
            panelGo.SetActive(false);
        }

        private Button CreateMenuButton(string label, bool isDanger, float itemHeight, float labelPadX, out TextMeshProUGUI labelTmp)
        {
            var go = new GameObject("MenuItem_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_contextContent, false);

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, itemHeight);

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = itemHeight;
            le.preferredHeight = itemHeight;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(img, Color.white, _theme.ButtonCornerMultiplier);
            else
                img.color = Color.white;

            Color hoverCol = isDanger
                ? (_theme != null ? _theme.DangerHover : DangerHover)
                : (_theme != null ? _theme.SurfaceHover : MenuHover);
            Color pressedCol = isDanger
                ? (_theme != null ? _theme.DangerHover : DangerHover)
                : (_theme != null ? _theme.SurfacePressed : MenuPressed);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = hoverCol,
                pressedColor = pressedCol,
                selectedColor = hoverCol,
                disabledColor = new Color(0.92f, 0.94f, 0.96f, 0.8f),
                colorMultiplier = 1f,
                fadeDuration = 0.06f
            };

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = new Vector2(labelPadX, 0f);
            txtRect.offsetMax = new Vector2(-labelPadX, 0f);

            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(labelTmp, 18f, isDanger ? DangerText : TextPrimary, TextAlignmentOptions.MidlineLeft);
            labelTmp.overflowMode = TextOverflowModes.Ellipsis;
            labelTmp.text = label;
            labelTmp.raycastTarget = false;

            return btn;
        }

        private void ClearMenuButtons()
        {
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                if (_menuButtons[i] != null)
                    UnityEngine.Object.Destroy(_menuButtons[i]);
            }
            _menuButtons.Clear();
        }

        private void BuildRenameDialogUi()
        {
            _renameBackdrop = new GameObject("RenameBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _renameBackdrop.transform.SetParent(_overlayRoot, false);
            var bdRect = _renameBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;
            _renameBackdrop.GetComponent<Image>().color = new Color(0.06f, 0.12f, 0.19f, 0.34f);

            var bdBtn = _renameBackdrop.GetComponent<Button>();
            bdBtn.transition = Selectable.Transition.None;
            bdBtn.onClick.AddListener(HideRenameDialog);

            var cardBorder = new GameObject("RenameDialogBorder", typeof(RectTransform), typeof(Image));
            cardBorder.transform.SetParent(_renameBackdrop.transform, false);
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

            var header = new GameObject("Header", typeof(RectTransform), typeof(Image));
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
            ApplyFont(_renameTitle, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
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
            ApplyFont(phTmp, 21f, TextMuted, TextAlignmentOptions.MidlineLeft);
            phTmp.text = "请输入新名称";

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(viewportGo.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            var txtTmp = txtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(txtTmp, 21f, TextPrimary, TextAlignmentOptions.MidlineLeft);

            _renameInput = inputGo.GetComponent<TMP_InputField>();
            inputGo.AddComponent<DesktopTextInput>();
            _renameInput.targetGraphic = inputBg;
            _renameInput.textViewport = vpRect;
            _renameInput.textComponent = txtTmp;
            _renameInput.placeholder = phTmp;
            if (_font != null)
                _renameInput.fontAsset = _font;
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
            ApplyFont(_renameHint, 16f, TextMuted, TextAlignmentOptions.TopLeft);
            _renameHint.textWrappingMode = TextWrappingModes.Normal;
            _renameHint.raycastTarget = false;
            hintGo.SetActive(false);

            var cancelBtn = CreateDialogButton(card.transform, "CancelBtn", "取消", TextPrimary, AccentBg, AccentHover);
            var cancelRect = cancelBtn.GetComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(1f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0f);
            cancelRect.pivot = new Vector2(1f, 0f);
            cancelRect.anchoredPosition = new Vector2(-132f, 16f);
            cancelRect.sizeDelta = new Vector2(96f, 38f);
            cancelBtn.onClick.AddListener(HideRenameDialog);

            var confirmBtn = CreateDialogButton(card.transform, "ConfirmBtn", "确定", Color.white, NavyBg, new Color(0.16f, 0.28f, 0.42f, 1f));
            var confirmRect = confirmBtn.GetComponent<RectTransform>();
            confirmRect.anchorMin = new Vector2(1f, 0f);
            confirmRect.anchorMax = new Vector2(1f, 0f);
            confirmRect.pivot = new Vector2(1f, 0f);
            confirmRect.anchoredPosition = new Vector2(-20f, 16f);
            confirmRect.sizeDelta = new Vector2(96f, 38f);
            confirmBtn.onClick.AddListener(SubmitRename);

            _renameBackdrop.SetActive(false);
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
            ApplyFont(tmp, 19f, textColor, TextAlignmentOptions.Center);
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

        private void BuildFolderPickerUi()
        {
            _folderPickerBackdrop = new GameObject("FolderPickerBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _folderPickerBackdrop.transform.SetParent(_overlayRoot, false);
            var bdRect = _folderPickerBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;
            _folderPickerBackdrop.GetComponent<Image>().color = _theme != null
                ? _theme.BackdropDimColor
                : new Color(0f, 0f, 0f, 0.34f);

            var bdBtn = _folderPickerBackdrop.GetComponent<Button>();
            bdBtn.transition = Selectable.Transition.None;
            bdBtn.onClick.AddListener(HideFolderPicker);

            var borderGo = new GameObject("FolderPickerBorder", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(_folderPickerBackdrop.transform, false);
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
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image));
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
            ApplyFont(_folderPickerTitle, 18f, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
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
            ApplyFont(_folderPickerPathText, 14f, TextMuted, TextAlignmentOptions.MidlineLeft);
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
                "CancelBtn",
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
                "ConfirmBtn",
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
            confirmBtn.onClick.AddListener(SubmitFolderPicker);

            _folderPickerBackdrop.SetActive(false);
        }

        private void PopulateFolderPickerRows()
        {
            ClearFolderPickerRows();
            if (_fileSystem == null || _folderPickerListContent == null)
                return;

            var folders = _fileSystem.GetAllFoldersHierarchical();
            for (int i = 0; i < folders.Count; i++)
            {
                var (folder, depth) = folders[i];
                var rowGo = new GameObject("FolderRow_" + folder.Id, typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(FolderIconPointerHandler));
                rowGo.transform.SetParent(_folderPickerListContent, false);

                var le = rowGo.GetComponent<LayoutElement>();
                le.minHeight = 36f;
                le.preferredHeight = 36f;

                var bg = rowGo.GetComponent<Image>();
                bg.color = Color.clear;

                _folderPickerRowBgs[folder.Id] = bg;

                float indent = 12f + depth * 22f;

                if (_folderSprite != null)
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
                    iImg.sprite = _folderSprite;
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
                ApplyFont(lTmp, 15.5f, TextPrimary, TextAlignmentOptions.MidlineLeft);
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
            foreach (var kv in _folderPickerRowBgs)
            {
                if (kv.Value != null)
                    kv.Value.color = string.Equals(kv.Key, folderId, StringComparison.Ordinal) ? AeroTheme.SelectionBg : Color.clear;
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
            _folderPickerRowBgs.Clear();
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

        private void BuildDragGhostUi()
        {
            _dragGhost = new GameObject("FolderDragGhost", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            _dragGhost.transform.SetParent(_overlayRoot, false);
            _dragGhostRect = _dragGhost.GetComponent<RectTransform>();
            _dragGhostRect.anchorMin = new Vector2(0.5f, 0.5f);
            _dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
            _dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
            _dragGhostRect.sizeDelta = new Vector2(118f, 102f);

            var cg = _dragGhost.GetComponent<CanvasGroup>();
            cg.alpha = 0.90f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var bg = _dragGhost.GetComponent<Image>();
            _dragGhostBg = bg;
            if (_theme != null)
            {
                _theme.ApplyRoundedFill(bg, new Color(0.88f, 0.94f, 0.99f, 0.78f), _theme.ButtonCornerMultiplier);
                _theme.AttachSoftShadow(_dragGhost.transform, spread: 12f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.7f);
            }
            else
            {
                bg.color = new Color(0.88f, 0.94f, 0.99f, 0.72f);
            }
            bg.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(_dragGhost.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -8f);
            iconRect.sizeDelta = new Vector2(56f, 56f);
            _dragGhostIcon = iconGo.GetComponent<Image>();
            _dragGhostIcon.preserveAspect = true;
            _dragGhostIcon.raycastTarget = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(_dragGhost.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 0f);
            labelRect.pivot = new Vector2(0.5f, 0f);
            labelRect.anchoredPosition = new Vector2(0f, 6f);
            labelRect.sizeDelta = new Vector2(-8f, 28f);
            _dragGhostLabel = labelGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_dragGhostLabel, 19f, TextPrimary, TextAlignmentOptions.Center);
            _dragGhostLabel.overflowMode = TextOverflowModes.Ellipsis;
            _dragGhostLabel.raycastTarget = false;

            _dragGhostHintPill = new GameObject("PetFeedHintPill", typeof(RectTransform), typeof(Image));
            _dragGhostHintPill.transform.SetParent(_dragGhost.transform, false);
            var pillRect = _dragGhostHintPill.GetComponent<RectTransform>();
            pillRect.anchorMin = new Vector2(0.5f, 0f);
            pillRect.anchorMax = new Vector2(0.5f, 0f);
            pillRect.pivot = new Vector2(0.5f, 1f);
            pillRect.anchoredPosition = new Vector2(0f, -6f);
            pillRect.sizeDelta = new Vector2(158f, 28f);
            _dragGhostHintBg = _dragGhostHintPill.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(_dragGhostHintBg, new Color(0.14f, 0.56f, 0.34f, 0.95f), _theme.BadgeCornerMultiplier);
            else
                _dragGhostHintBg.color = new Color(0.14f, 0.56f, 0.34f, 0.95f);
            _dragGhostHintBg.raycastTarget = false;

            var pillTxtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            pillTxtGo.transform.SetParent(_dragGhostHintPill.transform, false);
            var ptRect = pillTxtGo.GetComponent<RectTransform>();
            ptRect.anchorMin = Vector2.zero;
            ptRect.anchorMax = Vector2.one;
            ptRect.offsetMin = Vector2.zero;
            ptRect.offsetMax = Vector2.zero;
            _dragGhostHintText = pillTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(_dragGhostHintText, 15f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            _dragGhostHintText.raycastTarget = false;
            _dragGhostHintPill.SetActive(false);

            _dragGhost.SetActive(false);
        }

        private Vector2 ScreenToOverlayLocal(Vector2 screenPos)
        {
            Camera cam = _rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _rootCanvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRoot, screenPos, cam, out var localPoint);
            return localPoint;
        }

        private void ApplyFont(TMP_Text tmp, float size, Color color, TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
        {
            if (_font != null)
                tmp.font = _font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.richText = false;
        }
    }
}
