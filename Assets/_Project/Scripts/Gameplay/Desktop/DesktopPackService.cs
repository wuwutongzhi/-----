using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWCraft;
using WWEvent;
using WWItem;

namespace DesktopGame
{
    public readonly struct TextCompileSaveResult
    {
        public readonly bool Saved;
        public readonly bool Compiled;
        public readonly string DisplayName;
        public readonly string ToastMessage;
        public readonly bool RevertedFromSpecial;

        public TextCompileSaveResult(
            bool saved,
            bool compiled,
            string displayName,
            string toastMessage,
            bool revertedFromSpecial)
        {
            Saved = saved;
            Compiled = compiled;
            DisplayName = displayName;
            ToastMessage = toastMessage;
            RevertedFromSpecial = revertedFromSpecial;
        }
    }

    public readonly struct PackFolderResult
    {
        public readonly bool Success;
        public readonly string ErrorTitle;
        public readonly string ErrorMessage;
        public readonly ComputerFileRecord CreatedFile;

        public PackFolderResult(bool success, string errorTitle, string errorMessage, ComputerFileRecord createdFile)
        {
            Success = success;
            ErrorTitle = errorTitle;
            ErrorMessage = errorMessage;
            CreatedFile = createdFile;
        }
    }

    /// <summary>
    /// Scoped business service bridging ComputerFileSystemStore, WWItem (ItemCatalog), and WWCraft (CraftService).
    /// Handles item metadata/visual lookup, special .txt script compilation, and folder-to-.zip crafting.
    /// </summary>
    public sealed class DesktopPackService
    {
        private readonly ComputerFileSystemStore _fileSystem;
        private readonly ItemCatalog _itemCatalog;
        private readonly CraftDatabase _craftDatabase;
        private readonly CraftService _craftService;
        private readonly IEventBus _eventBus;

        public ItemCatalog ItemCatalog => _itemCatalog;
        public CraftDatabase CraftDatabase => _craftDatabase;
        public CraftService CraftService => _craftService;

        public DesktopPackService(
            ComputerFileSystemStore fileSystem,
            ItemCatalog itemCatalog = null,
            CraftDatabase craftDatabase = null,
            CraftService craftService = null,
            IEventBus eventBus = null)
        {
            _fileSystem = fileSystem;
            _itemCatalog = itemCatalog;
            _craftDatabase = craftDatabase;
            _craftService = craftService ?? (craftDatabase != null ? new CraftService(craftDatabase) : null);
            _eventBus = eventBus;
        }

        public ItemDefinition FindItem(string itemId)
        {
            if (_itemCatalog != null && _itemCatalog.TryGetItem(itemId, out var item))
                return item;
            return null;
        }

        public ItemDefinition FindArchiveItem(string itemId)
        {
            var item = FindItem(itemId);
            return item?.GetPayload<DesktopFileItemPayload>()?.Kind == ComputerFileKind.Archive ? item : null;
        }

        public Sprite ResolveImageSprite(string imageKey) =>
            DesktopCraftHelper.ResolveImageSprite(_itemCatalog, imageKey);

        public DesktopFileVisualStyle ResolveFileVisualStyle(ComputerFileEntry file) =>
            DesktopCraftHelper.ResolveVisualStyle(_itemCatalog, file);

        /// <summary>
        /// Saves text content and runs compilation checks against WWItem special .txt items.
        /// Grants a stable ItemId & glowing visual style on match, or reverts to plain .txt if broken.
        /// </summary>
        public async UniTask<TextCompileSaveResult> SaveAndCompileTextFileAsync(string fileId, string newText)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(fileId))
                return default;

            bool hadFile = _fileSystem.TryGetFile(fileId, out var prevFile);
            string prevRuleId = hadFile ? prevFile.CompiledRuleId : string.Empty;

            if (_itemCatalog != null && hadFile && prevFile.Kind == ComputerFileKind.Text)
            {
                if (DesktopCraftHelper.TryCompileText(_itemCatalog, newText, out var matchedItem, out var matchedRule))
                {
                    bool saved = await _fileSystem.UpdateFileTextAsync(
                        fileId,
                        newText,
                        applyCompilationResult: true,
                        compiledMaterialId: matchedItem.Id,
                        compiledRuleId: matchedItem.Id);

                    string display = string.IsNullOrWhiteSpace(matchedItem.DisplayName) ? matchedItem.Id : matchedItem.DisplayName;
                    string toast = string.IsNullOrWhiteSpace(matchedRule.CompileSuccessToast)
                        ? $"✦ 代码校验通过！已转化为特殊脚本「{display}」"
                        : matchedRule.CompileSuccessToast.Replace("{name}", display);

                    return new TextCompileSaveResult(saved, compiled: true, display, toast, revertedFromSpecial: false);
                }

                bool reverted = await _fileSystem.UpdateFileTextAsync(
                    fileId,
                    newText,
                    applyCompilationResult: true,
                    compiledMaterialId: string.Empty,
                    compiledRuleId: string.Empty);

                return new TextCompileSaveResult(
                    reverted,
                    compiled: false,
                    prevFile.Name,
                    toastMessage: null,
                    revertedFromSpecial: reverted && !string.IsNullOrEmpty(prevRuleId));
            }

            bool fallbackSaved = await _fileSystem.UpdateFileTextAsync(fileId, newText);
            return new TextCompileSaveResult(fallbackSaved, compiled: false, prevFile.Name, null, false);
        }

        public async UniTask<PackFolderResult> PackFolderAsync(
            ComputerFolderEntry folder,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows)
        {
            if (_fileSystem == null || string.IsNullOrEmpty(folder.Id))
                return new PackFolderResult(false, "压缩失败", "当前文件系统不可用。", null);

            var childFiles = _fileSystem.GetChildFiles(folder.Id);
            if (_craftService == null || _craftDatabase == null)
                return new PackFolderResult(false, "压缩失败", "当前没有可用的压缩配方。", null);

            if (childFiles == null || childFiles.Count == 0)
                return new PackFolderResult(false, "不满足压缩条件", $"「{folder.Name}」是空文件夹，请先放入所需素材。", null);

            var entries = new List<CraftEntry>(childFiles.Count);
            for (int i = 0; i < childFiles.Count; i++)
                entries.Add(DesktopCraftHelper.BuildCraftEntry(_itemCatalog, childFiles[i]));

            var exec = _craftService.TryCraftManual(entries);
            if (!exec.Success || exec.Recipe == null)
            {
                string reason = string.IsNullOrWhiteSpace(exec.FailureReason) ? "请检查文件夹中的素材。" : exec.FailureReason;
                return new PackFolderResult(false, "不满足压缩条件", $"无法压缩「{folder.Name}」。{reason}", null);
            }

            var payload = exec.Recipe.GetPayload<DesktopPackRecipePayload>();
            string targetParentId = string.IsNullOrEmpty(folder.ParentId) || folder.Id == ComputerFileSystemStore.DesktopId
                ? ComputerFileSystemStore.DesktopId
                : folder.ParentId;

            string desiredBaseName = payload != null && !string.IsNullOrWhiteSpace(payload.OutputBaseName)
                ? payload.OutputBaseName.Trim()
                : folder.Name;

            var archiveItem = exec.ProducedOutputs.Count == 1 && exec.ProducedOutputs[0].Count == 1
                ? FindArchiveItem(exec.ProducedOutputs[0].Id)
                : null;
            if (!string.IsNullOrWhiteSpace(archiveItem?.DisplayName))
                desiredBaseName = archiveItem.DisplayName;

            string recipeId = exec.Recipe.Id ?? string.Empty;
            string recipeLabel = archiveItem?.Description;
            if (string.IsNullOrWhiteSpace(recipeLabel))
                recipeLabel = !string.IsNullOrWhiteSpace(exec.Recipe.DisplayName) ? exec.Recipe.DisplayName : "打包压缩包";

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

            string consumeFolderId = payload != null && payload.ConsumeSourceFolder && !folder.IsBuiltIn
                ? folder.Id
                : null;

            List<string> consumeFileIds = null;
            if (exec.Match?.MatchedSlices != null)
            {
                consumeFileIds = new List<string>();
                for (int i = 0; i < exec.Match.MatchedSlices.Count; i++)
                {
                    var slice = exec.Match.MatchedSlices[i];
                    if ((slice.Consume || consumeFolderId != null) && !string.IsNullOrEmpty(slice.InstanceKey))
                        consumeFileIds.Add(slice.InstanceKey);
                }
            }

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
                consumeFolderId,
                itemId: archiveItem?.Id,
                sourceFolderId: folder.Id,
                consumeFileIds: consumeFileIds);

            if (created == null)
                return new PackFolderResult(false, "压缩失败", "无法创建压缩包，请重试。", null);

            string outputItemId = archiveItem?.Id ?? string.Empty;
            _eventBus?.Publish(new CraftArchivePackedEvent(recipeId, outputItemId, created.Id, created.FullName));
            if (!string.IsNullOrEmpty(outputItemId))
                _eventBus?.EmitSignal(DesktopEventKeys.CraftPacked(outputItemId), nameof(DesktopPackService), created.Id);
            _eventBus?.EmitSignal(DesktopEventKeys.CraftPackedAny, nameof(DesktopPackService), outputItemId);

            return new PackFolderResult(true, null, null, created);
        }
    }
}
