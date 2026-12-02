using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    [CreateAssetMenu(menuName = "DesktopGame/Browser Resource Catalog")]
    public sealed class BrowserResourceCatalog : ScriptableObject
    {
        [SerializeField] private string _siteId = BrowserResourceStore.DefaultSiteId;
        [SerializeField] private BrowserResource[] _resources = Array.Empty<BrowserResource>();

        public string SiteId => _siteId;
        public IReadOnlyList<BrowserResource> Resources => _resources;
    }

    [Serializable]
    public sealed class BrowserResource
    {
        public string Id;
        public string SiteId;
        public string FileName;
        public string Extension;
        public string Uploader;
        public string Description;
        public string Text;
        public string ImageKey;
        public string VideoKey;
        public string ItemId;
        public string MaterialId;
        public string PackRecipeId;
        public string PackSummary;
        public bool SearchOnly;
        [Min(0)] public int InitialDownloads;

        public ComputerFileKind Kind => ComputerFileExtensions.ResolveKind(Extension);
        public string FullName => FileName + Extension;
    }
}
