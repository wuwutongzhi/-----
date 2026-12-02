using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using WWCraft.Editor;
using WWItem;

namespace DesktopGame.Editor
{
    /// <summary>
    /// Exposes DesktopItemCatalog items and file tags to WWCraft Studio dropdowns & validation
    /// while keeping WWItem and WWCraft plugins completely decoupled.
    /// </summary>
    public sealed class DesktopItemCraftKeyProvider : ICraftKeyProvider
    {
        private const string ItemCatalogPath = "Assets/_Project/Config/DesktopItemCatalog.asset";

        public int Order => 10;
        public string ProviderName => "WWItem (DesktopItemCatalog)";

        public void CollectMaterials(List<CraftMaterialDescriptor> materials)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            if (catalog?.Items == null)
                return;

            foreach (var item in catalog.Items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id))
                    continue;

                var payload = item.GetPayload<DesktopFileItemPayload>();
                materials.Add(new CraftMaterialDescriptor
                {
                    Id = item.Id.Trim(),
                    DisplayName = item.DisplayName,
                    Category = item.Category,
                    Extension = payload?.Extension ?? string.Empty,
                    Tags = item.Tags != null ? new List<string>(item.Tags) : new List<string>(),
                    PreviewSprite = item.Icon,
                    AccentColor = payload != null ? payload.AccentColor : new Color(0.28f, 0.56f, 0.86f, 1f),
                    SourceProvider = ProviderName
                });
            }
        }

        public void CollectTags(List<string> tags)
        {
            tags.Add("File.Txt");
            tags.Add("File.Story");
            tags.Add("File.Img");
            tags.Add("File.Video");
            tags.Add("File.Fbx");
            tags.Add("File.Act");
            tags.Add("File.Mat");
            tags.Add("File.Zip");
            tags.Add("File.Corrupted");

            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            if (catalog?.Items == null)
                return;

            foreach (var item in catalog.Items)
            {
                if (item?.Tags == null)
                    continue;
                for (int i = 0; i < item.Tags.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(item.Tags[i]))
                        tags.Add(item.Tags[i].Trim());
                }
            }
        }

        public bool TryOpenProviderSource()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemCatalogPath);
            if (catalog == null)
                return false;

            AssetDatabase.OpenAsset(catalog);
            return true;
        }
    }
}
