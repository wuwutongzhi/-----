using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace WWFrame.Services.SoundService
{
    [CreateAssetMenu(fileName = "SoundCatalog", menuName = "WWFrame/Sound Catalog")]
    public sealed class SoundCatalog : ScriptableObject
    {
        [Serializable]
        internal struct Entry
        {
            [SerializeField] private string _key;
            [SerializeField] private AssetReferenceT<AudioClip> _clip;
            [SerializeField] private bool _preload;

            public string Key => _key;
            public AssetReferenceT<AudioClip> Clip => _clip;
            public bool Preload => _preload;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        internal IReadOnlyList<Entry> Entries => _entries;
    }
}
