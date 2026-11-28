using System;
using System.Collections.Generic;
using UnityEngine;

namespace WWCraft
{
    /// <summary>
    /// Optional standalone material library asset that can be shared across multiple CraftDatabases
    /// (e.g. Forging DB, Alchemy DB, and Talent DB sharing a global item catalog).
    /// Single-database projects can simply use CraftDatabase's built-in Materials list.
    /// </summary>
    [CreateAssetMenu(fileName = "CraftMaterialLibrary", menuName = "WWCraft/Craft Material Library")]
    public sealed class CraftMaterialLibrary : ScriptableObject
    {
        [SerializeField] private string _libraryName = "共享素材库";
        [SerializeField] private List<CraftMaterialDef> _materials = new();

        public string LibraryName
        {
            get => _libraryName;
            set => _libraryName = value ?? string.Empty;
        }

        public IReadOnlyList<CraftMaterialDef> Materials => _materials;
        public List<CraftMaterialDef> MutableMaterials => _materials;

        public CraftMaterialDef GetMaterialById(string materialId)
        {
            if (string.IsNullOrWhiteSpace(materialId) || _materials == null)
                return null;

            string target = materialId.Trim();
            for (int i = 0; i < _materials.Count; i++)
            {
                var m = _materials[i];
                if (m != null && string.Equals(m.Id, target, StringComparison.OrdinalIgnoreCase))
                    return m;
            }
            return null;
        }
    }
}
