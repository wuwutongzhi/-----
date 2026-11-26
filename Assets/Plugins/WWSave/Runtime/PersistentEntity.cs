using System;
using System.Linq;
using UnityEngine;

namespace WWSave
{
    public interface IEntitySaveBindings
    {
        void RegisterSaveBindings(SaveBindings bindings);
    }

    [DisallowMultipleComponent]
    public sealed class PersistentEntity : MonoBehaviour
    {
        [SerializeField] private string _id;
        public string Id => _id;
        internal string PrefabId { get; private set; }
        internal SaveBindings Bindings { get; private set; }

        internal void Initialize(string id, string prefabId)
        {
            if (Bindings != null || !Guid.TryParseExact(id, "N", out _))
                throw new SaveFailure(SaveError.InvalidData, $"Invalid or repeated persistent entity initialization for '{name}'.");
            _id = id;
            PrefabId = prefabId;
            Bindings = new SaveBindings();
            foreach (var provider in GetComponents<MonoBehaviour>().OfType<IEntitySaveBindings>())
                provider.RegisterSaveBindings(Bindings);
        }
    }
}
