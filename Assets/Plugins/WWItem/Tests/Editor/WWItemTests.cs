using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WWItem;
using WWItem.Editor;

namespace WWItem.Tests.Editor
{
    public sealed class WWItemTests
    {
        [Serializable]
        private sealed class DummyPayload : ItemPayload
        {
            public bool Invalid;

            public override void CollectValidationIssues(ICollection<string> issues)
            {
                if (Invalid)
                    issues.Add("Dummy payload error");
            }
        }

        private ItemCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = ScriptableObject.CreateInstance<ItemCatalog>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_catalog != null)
                UnityEngine.Object.DestroyImmediate(_catalog);
        }

        private List<ItemDefinition> MutableItems()
        {
            var field = typeof(ItemCatalog).GetField("_items", BindingFlags.NonPublic | BindingFlags.Instance);
            return (List<ItemDefinition>)field.GetValue(_catalog);
        }

        [Test]
        public void ItemDefinition_IdValidation_And_HierarchyTags()
        {
            Assert.IsTrue(ItemDefinition.IsValidId("zip_vivian.driver-1"));
            Assert.IsFalse(ItemDefinition.IsValidId(""));
            Assert.IsFalse(ItemDefinition.IsValidId("bad id"));

            var item = new ItemDefinition
            {
                Id = "shader_txt",
                Tags = new List<string> { "file/code/shader", "special" }
            };

            Assert.IsTrue(item.HasTag("file/code/shader"));
            Assert.IsTrue(item.HasTag("file/code"));
            Assert.IsTrue(item.HasTag("FILE"));
            Assert.IsFalse(item.HasTag("file/code", matchHierarchy: false));
            Assert.IsFalse(item.HasTag("fil"));
        }

        [Test]
        public void ItemCatalog_Lookup_Category_Tag_And_CacheInvalidation()
        {
            var list = MutableItems();
            list.Add(new ItemDefinition
            {
                Id = "zip_driver",
                DisplayName = "驱动包",
                Category = "Archive",
                Tags = new List<string> { "archive/pet", "zip" },
                Payload = new DummyPayload()
            });
            list.Add(new ItemDefinition
            {
                Id = "model_fbx",
                DisplayName = "模型",
                Category = "Material",
                Tags = new List<string> { "file/model" }
            });
            _catalog.InvalidateCache();

            Assert.IsTrue(_catalog.HasItem("ZIP_DRIVER"));
            Assert.IsTrue(_catalog.TryGetItem(" zip_driver ", out var driver));
            Assert.IsNotNull(driver.GetPayload<DummyPayload>());

            var archives = _catalog.GetItemsByCategory("archive");
            Assert.AreEqual(1, archives.Count);
            Assert.AreEqual("zip_driver", archives[0].Id);

            var byParentTag = _catalog.GetItemsByTag("archive");
            Assert.AreEqual(1, byParentTag.Count);
            Assert.AreEqual("zip_driver", byParentTag[0].Id);

            var categories = _catalog.CollectDistinctCategories();
            CollectionAssert.AreEqual(new[] { "Archive", "Material" }, categories);

            var tags = _catalog.CollectAllTags(includeParents: true);
            CollectionAssert.Contains(tags, "archive");
            CollectionAssert.Contains(tags, "archive/pet");
            CollectionAssert.Contains(tags, "file");
            CollectionAssert.Contains(tags, "file/model");

            list.Add(new ItemDefinition { Id = "new_item", DisplayName = "新物品" });
            _catalog.InvalidateCache();
            Assert.IsTrue(_catalog.HasItem("new_item"));
        }

        [Test]
        public void ItemCatalogValidator_ReportsDuplicateIdMissingNameAndPayloadIssues()
        {
            var list = MutableItems();
            list.Add(new ItemDefinition { Id = "dup", DisplayName = "A", Tags = new List<string> { "t1", "T1" } });
            list.Add(new ItemDefinition { Id = "dup", DisplayName = "", Payload = new DummyPayload { Invalid = true } });

            var issues = ItemCatalogValidator.Inspect(_catalog);
            Assert.IsTrue(issues.Exists(i => i.Index == 0 && i.Message.Contains("重复")));
            Assert.IsTrue(issues.Exists(i => i.Index == 1 && i.Message.Contains("重复")));
            Assert.IsTrue(issues.Exists(i => i.Index == 1 && i.Message.Contains("显示名称")));
            Assert.IsTrue(issues.Exists(i => i.Index == 1 && i.Message.Contains("Dummy payload error")));
        }
    }
}
