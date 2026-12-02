using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WWCraft;
using WWFrame.Managers.UIManager;
using WWItem;

namespace DesktopGame.Tests.Editor
{
    public sealed class AssetSerializationIntegrityTests
    {
        [Test]
        public void DesktopUIRootPrefab_DeserializesFloatingLayerIntact()
        {
            const string path = "Assets/_Project/Prefabs/UI/DesktopScene/Desktop/DesktopUIRoot.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, $"Expected DesktopUIRoot prefab at '{path}'.");

            var uiRoot = prefab.GetComponent<UIRoot>();
            Assert.IsNotNull(uiRoot, "DesktopUIRoot prefab must contain UIRoot component.");

            var field = typeof(UIRoot).GetField("_aboveOverlayFloatingLayer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Expected _aboveOverlayFloatingLayer field on UIRoot.");

            var layer = field.GetValue(uiRoot) as RectTransform;
            Assert.IsNotNull(layer, "Serialized _aboveOverlayFloatingLayer reference must be preserved via [FormerlySerializedAs].");
        }
        [Test]
        public void ItemCatalogAssets_DeserializeDesktopFilePayloadsIntact()
        {
            VerifyItemCatalog("Assets/_Project/Config/DesktopItemCatalog.asset");
            VerifyItemCatalog("Assets/_Project/Config/CraftItemPetTestItemCatalog.asset");
        }

        [Test]
        public void CraftDatabaseAsset_DeserializesDesktopPackPayloadsIntact()
        {
            const string path = "Assets/_Project/Config/DesktopCraftDatabase.asset";
            var db = AssetDatabase.LoadAssetAtPath<CraftDatabase>(path);
            Assert.IsNotNull(db, $"Expected CraftDatabase at '{path}'.");
            Assert.IsNotNull(db.Recipes);
            Assert.Greater(db.Recipes.Count, 0, "Expected at least one CraftRecipe in DesktopCraftDatabase.");

            int payloadCount = 0;
            foreach (var recipe in db.Recipes)
            {
                Assert.IsNotNull(recipe, "CraftDatabase contains a null recipe entry.");
                if (recipe.Payload != null)
                {
                    Assert.IsInstanceOf<DesktopPackRecipePayload>(
                        recipe.Payload,
                        $"Recipe '{recipe.Id}' payload failed to deserialize as DesktopPackRecipePayload.");
                    payloadCount++;
                }
            }

            Assert.Greater(payloadCount, 0, "Expected at least one recipe with DesktopPackRecipePayload.");
        }

        private static void VerifyItemCatalog(string path)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(path);
            Assert.IsNotNull(catalog, $"Expected ItemCatalog at '{path}'.");
            Assert.IsNotNull(catalog.Items);
            Assert.Greater(catalog.Items.Count, 0, $"Expected items in '{path}'.");

            int payloadCount = catalog.Items.Count(item => item?.Payload is DesktopFileItemPayload);
            Assert.Greater(payloadCount, 0, $"Expected DesktopFileItemPayload instances in '{path}'.");

            foreach (var item in catalog.Items)
            {
                Assert.IsNotNull(item, $"ItemCatalog '{path}' contains a null ItemDefinition.");
                if (item.Payload != null)
                {
                    Assert.IsInstanceOf<DesktopFileItemPayload>(
                        item.Payload,
                        $"Item '{item.Id}' in '{path}' payload failed to deserialize as DesktopFileItemPayload.");
                }
            }
        }
    }
}
