using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace WWSave
{
    [DisallowMultipleComponent]
    public sealed class SaveSceneRoot : MonoBehaviour, ISaveReferenceResolver
    {
        [SerializeField] private string _sceneId;
        [SerializeField] private Transform _gameplayRoot;
        [SerializeField] private SavePrefabCatalog _prefabs;
        private readonly Dictionary<string, PersistentEntity> _entities = new(StringComparer.Ordinal);
        private readonly HashSet<string> _deleted = new(StringComparer.Ordinal);
        private JObject _previous = new();
        private bool _initialized;
        private bool _restoring = true;

        public string SceneId => _sceneId;

        public PersistentEntity FindEntity(string entityId) =>
            entityId != null && _entities.TryGetValue(entityId, out var entity) && entity ? entity : null;

        public PersistentEntity Spawn(string prefabId) => Spawn(prefabId, Guid.NewGuid().ToString("N"), false);

        public bool DeleteEntity(string entityId)
        {
            EnsureReady(false);
            if (!_entities.Remove(entityId, out var entity))
                return false;
            if (entity.PrefabId == null)
                _deleted.Add(entityId);
            _previous.Remove(entityId);
            Remove(entity);
            return true;
        }

        internal void Initialize()
        {
            if (_initialized || string.IsNullOrWhiteSpace(_sceneId) || !_gameplayRoot ||
                _gameplayRoot.gameObject.activeSelf || !_gameplayRoot.IsChildOf(transform) || _gameplayRoot == transform)
                throw new SaveFailure(SaveError.RestoreFailed,
                    $"Scene '{_sceneId}' requires a fresh SaveSceneRoot with an inactive child gameplay root.");

            foreach (var entity in _gameplayRoot.GetComponentsInChildren<PersistentEntity>(true))
            {
                if (!Guid.TryParseExact(entity.Id, "N", out _) || _entities.ContainsKey(entity.Id) ||
                    entity.transform != _gameplayRoot && entity.transform.parent.GetComponentInParent<PersistentEntity>(true))
                    throw new SaveFailure(SaveError.InvalidData,
                        $"Scene '{_sceneId}' has a missing, duplicate or nested entity ID on '{entity.name}'.");
                entity.Initialize(entity.Id, null);
                _entities.Add(entity.Id, entity);
            }
            _initialized = true;
        }

        internal JObject Capture()
        {
            EnsureReady(false);
            if (_entities.Values.Any(entity => !entity))
                throw new SaveFailure(SaveError.CaptureFailed,
                    $"A persistent entity in '{_sceneId}' was destroyed directly. Use DeleteEntity.");
            var entities = new JObject();
            foreach (var entry in _entities.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                var previous = _previous[entry.Key] as JObject;
                string prefabId = entry.Value.PrefabId;
                entities[entry.Key] = new JObject
                {
                    ["prefabId"] = prefabId == null ? JValue.CreateNull() : new JValue(prefabId),
                    ["components"] = entry.Value.Bindings.Capture(previous?["components"] as JObject)
                };
            }
            return new JObject
            {
                ["deleted"] = new JArray(_deleted.OrderBy(id => id, StringComparer.Ordinal)),
                ["entities"] = entities
            };
        }

        internal PreparedRestore[] ReconcileAndPrepare(JObject stored, SaveMigrations migrations)
        {
            EnsureReady(true);
            var saved = stored == null ? new JObject() : SaveDocument.Object(stored, "entities");
            if (stored != null)
            {
                if (stored["deleted"] is not JArray deleted)
                    throw new SaveFailure(SaveError.InvalidData, $"Scene '{_sceneId}' has an invalid deletion list.");
                foreach (var token in deleted)
                {
                    if (token.Type != JTokenType.String || !Guid.TryParseExact((string)token, "N", out _) ||
                        !_deleted.Add((string)token) || saved[(string)token] != null)
                        throw new SaveFailure(SaveError.InvalidData, $"Scene '{_sceneId}' has an invalid deleted entity ID.");
                    if (_entities.Remove((string)token, out var removed))
                        Remove(removed);
                }
                foreach (var entry in saved.Properties())
                {
                    if (!Guid.TryParseExact(entry.Name, "N", out _) || entry.Value is not JObject record)
                        throw new SaveFailure(SaveError.InvalidData, $"Scene '{_sceneId}' has an invalid saved entity.");
                    SaveDocument.Object(record, "components");
                    if (record["prefabId"]?.Type == JTokenType.String)
                        Spawn(SaveDocument.String(record, "prefabId"), entry.Name, true);
                    else if (record["prefabId"]?.Type != JTokenType.Null)
                        throw new SaveFailure(SaveError.InvalidData, $"Entity '{entry.Name}' has an invalid prefab ID.");
                    else if (!FindEntity(entry.Name))
                        throw new SaveFailure(SaveError.InvalidData, $"Scene '{_sceneId}' is missing entity '{entry.Name}'.");
                }
            }
            _previous = saved;
            return _entities.Values.SelectMany(entity =>
                entity.Bindings.Prepare(saved[entity.Id]?["components"] as JObject ?? new JObject(), migrations)).ToArray();
        }

        internal void Activate()
        {
            _restoring = false;
            _gameplayRoot.gameObject.SetActive(true);
        }

        internal void Suspend()
        {
            if (_gameplayRoot)
                _gameplayRoot.gameObject.SetActive(false);
        }

        private PersistentEntity Spawn(string prefabId, string id, bool restoring)
        {
            EnsureReady(restoring);
            if (_entities.ContainsKey(id) || _deleted.Contains(id))
                throw new SaveFailure(SaveError.InvalidData, $"Entity '{id}' already exists in '{_sceneId}'.");
            var prefab = _prefabs ? _prefabs.Find(prefabId) : null;
            if (!prefab)
                throw new SaveFailure(SaveError.InvalidData, $"Prefab '{prefabId}' is missing from scene '{_sceneId}'.");

            var staging = new GameObject("WWSave Spawn");
            staging.SetActive(false);
            staging.transform.SetParent(_gameplayRoot, false);
            PersistentEntity instance = null;
            try
            {
                instance = Instantiate(prefab, staging.transform, false);
                instance.Initialize(id, prefabId);
                _entities.Add(id, instance);
                instance.transform.SetParent(_gameplayRoot, false);
                return instance;
            }
            catch
            {
                _entities.Remove(id);
                if (instance)
                    Remove(instance);
                throw;
            }
            finally
            {
                Destroy(staging);
            }
        }

        private void EnsureReady(bool restoring)
        {
            if (!_initialized || _restoring != restoring)
                throw new InvalidOperationException($"Scene '{_sceneId}' is unavailable for this operation.");
        }

        private static void Remove(PersistentEntity entity)
        {
            if (!entity)
                return;
            entity.gameObject.SetActive(false);
            Destroy(entity.gameObject);
        }
    }
}
