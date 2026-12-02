using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WWCraft;
using WWEvent;
using WWItem;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopPackServiceTests
    {
        private string _tempDir;
        private GameSaveManager _saveManager;
        private ComputerFileSystemStore _fileSystem;
        private ItemCatalog _itemCatalog;
        private CraftDatabase _craftDatabase;
        private EventBus _eventBus;
        private readonly List<UnityEngine.Object> _createdObjects = new();

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "DesktopGameTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _saveManager = new GameSaveManager(_tempDir);
            _fileSystem = new ComputerFileSystemStore(_saveManager);
            _itemCatalog = ScriptableObject.CreateInstance<ItemCatalog>();
            _craftDatabase = ScriptableObject.CreateInstance<CraftDatabase>();
            _eventBus = new EventBus();
            _createdObjects.Add(_itemCatalog);
            _createdObjects.Add(_craftDatabase);
        }

        [TearDown]
        public void TearDown()
        {
            _eventBus?.Dispose();
            _fileSystem?.Dispose();
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        private void SetCatalogItems(params ItemDefinition[] items)
        {
            var field = typeof(ItemCatalog).GetField("_items", BindingFlags.NonPublic | BindingFlags.Instance);
            var list = (List<ItemDefinition>)field.GetValue(_itemCatalog);
            list.Clear();
            list.AddRange(items);
            _itemCatalog.InvalidateCache();
        }

        [Test]
        public void SpecialTxtCompileRule_MatchesModesCorrectly()
        {
            var exactRule = new SpecialTxtCompileRule
            {
                Enabled = true,
                MatchMode = SpecialTxtMatchMode.NormalizedExact,
                IgnoreExtraSpaces = true,
                ExpectedCode = "line1\n  line2   arg"
            };
            Assert.IsTrue(exactRule.Matches("\r\n  line1 \r\n\r\n line2\targ  \n"));
            Assert.IsFalse(exactRule.Matches("line1\nline3"));

            var orderedRule = new SpecialTxtCompileRule
            {
                Enabled = true,
                MatchMode = SpecialTxtMatchMode.ContainsAllLines,
                IgnoreExtraSpaces = true,
                ExpectedCode = "alpha\nbeta"
            };
            Assert.IsTrue(orderedRule.Matches("header\nalpha\nmiddle\nbeta\nfooter"));
            Assert.IsFalse(orderedRule.Matches("beta\nalpha"));

            var regexRule = new SpecialTxtCompileRule
            {
                Enabled = true,
                MatchMode = SpecialTxtMatchMode.Regex,
                ExpectedCode = @"^wake\s+\d+$"
            };
            Assert.IsTrue(regexRule.Matches("wake 42"));
            Assert.IsFalse(regexRule.Matches("sleep 42"));

            var invalidRegexRule = new SpecialTxtCompileRule
            {
                Enabled = true,
                MatchMode = SpecialTxtMatchMode.Regex,
                ExpectedCode = "[unclosed("
            };
            Assert.IsFalse(invalidRegexRule.Matches("anything"));
        }

        [UnityTest]
        public IEnumerator SaveAndCompileTextFileAsync_CompilesAndRevertsSpecialScript() => UniTask.ToCoroutine(async () =>
        {
            SetCatalogItems(new ItemDefinition
            {
                Id = "txt_driver",
                DisplayName = "驱动脚本",
                Payload = new DesktopFileItemPayload
                {
                    Extension = ComputerFileExtensions.Txt,
                    SpecialTxt = new SpecialTxtCompileRule
                    {
                        Enabled = true,
                        MatchMode = SpecialTxtMatchMode.NormalizedExact,
                        IgnoreExtraSpaces = true,
                        ExpectedCode = "boot vivian"
                    }
                }
            });

            var service = new DesktopPackService(_fileSystem, _itemCatalog, _craftDatabase, eventBus: _eventBus);
            var file = await _fileSystem.CreateTextFileAsync(ComputerFileSystemStore.DocumentsId, "script", "empty");

            var compileResult = await service.SaveAndCompileTextFileAsync(file.Id, "  boot   vivian  ");
            Assert.IsTrue(compileResult.Saved);
            Assert.IsTrue(compileResult.Compiled);
            Assert.IsFalse(compileResult.RevertedFromSpecial);
            Assert.IsTrue(_fileSystem.TryGetFile(file.Id, out var compiledEntry));
            Assert.IsTrue(compiledEntry.IsCompiledSpecialText);
            Assert.AreEqual("txt_driver", compiledEntry.CompiledRuleId);

            var revertResult = await service.SaveAndCompileTextFileAsync(file.Id, "broken code");
            Assert.IsTrue(revertResult.Saved);
            Assert.IsFalse(revertResult.Compiled);
            Assert.IsTrue(revertResult.RevertedFromSpecial);
            Assert.IsTrue(_fileSystem.TryGetFile(file.Id, out var revertedEntry));
            Assert.IsFalse(revertedEntry.IsCompiledSpecialText);
            Assert.IsEmpty(revertedEntry.CompiledRuleId);
        });

        [UnityTest]
        public IEnumerator PackFolderAsync_RejectsEmptyFolder_AndPacksValidIngredientsIntoZip() => UniTask.ToCoroutine(async () =>
        {
            SetCatalogItems(
                new ItemDefinition
                {
                    Id = "mat_core",
                    DisplayName = "核心脚本",
                    Payload = new DesktopFileItemPayload { Extension = ComputerFileExtensions.Txt }
                },
                new ItemDefinition
                {
                    Id = "zip_gift",
                    DisplayName = "测试礼盒",
                    Description = "测试描述",
                    Payload = new DesktopFileItemPayload { Extension = ComputerFileExtensions.Zip }
                });

            var recipe = ScriptableObject.CreateInstance<CraftRecipe>();
            _createdObjects.Add(recipe);
            recipe.Id = "recipe_gift";
            recipe.DisplayName = "制作测试礼盒";
            recipe.TriggerMode = CraftTriggerMode.Manual;
            recipe.PoolMatchMode = CraftPoolMatchMode.Contains;
            recipe.Ingredients.Add(new CraftIngredient
            {
                MatchMode = CraftIngredientMatchMode.ExactId,
                TargetKey = "mat_core",
                Count = 1,
                Consume = true
            });
            recipe.Outputs.Add(new CraftOutput { Id = "zip_gift", Count = 1 });
            recipe.Payload = new DesktopPackRecipePayload { ConsumeSourceFolder = true };
            _craftDatabase.AddRecipeReference(recipe);

            var service = new DesktopPackService(_fileSystem, _itemCatalog, _craftDatabase, eventBus: _eventBus);

            var emptyFolder = await _fileSystem.CreateFolderAsync(ComputerFileSystemStore.DesktopId, "EmptyBox");
            Assert.IsTrue(_fileSystem.TryGetFolder(emptyFolder.Id, out var emptyFolderEntry));
            var emptyResult = await service.PackFolderAsync(emptyFolderEntry, 1, 0, 12, 7);
            Assert.IsFalse(emptyResult.Success);

            await _fileSystem.CreateMaterialFileAsync(emptyFolder.Id, "core", ComputerFileExtensions.Txt, "mat_core");
            CraftArchivePackedEvent? packedEvent = null;
            var emittedSignals = new List<string>();
            using var subTyped = _eventBus.Subscribe<CraftArchivePackedEvent>(evt => packedEvent = evt);
            using var subSignal = _eventBus.SubscribeAllSignals(sig => emittedSignals.Add(sig.Key));

            var packResult = await service.PackFolderAsync(emptyFolderEntry, 2, 1, 12, 7);
            Assert.IsTrue(packResult.Success, packResult.ErrorMessage);
            Assert.IsNotNull(packResult.CreatedFile);
            Assert.AreEqual("zip_gift", packResult.CreatedFile.ItemId);
            Assert.AreEqual(ComputerFileExtensions.Zip, packResult.CreatedFile.Extension);
            Assert.IsFalse(_fileSystem.FolderExists(emptyFolder.Id), "Source folder should be consumed.");

            Assert.IsTrue(packedEvent.HasValue);
            Assert.AreEqual("recipe_gift", packedEvent.Value.RecipeId);
            Assert.AreEqual("zip_gift", packedEvent.Value.OutputItemId);
            CollectionAssert.Contains(emittedSignals, DesktopEventKeys.CraftPacked("zip_gift"));
            CollectionAssert.Contains(emittedSignals, DesktopEventKeys.CraftPackedAny);
        });
    }
}
