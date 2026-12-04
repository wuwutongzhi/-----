using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WWSave
{
    public sealed class SaveSystem
    {
        private const int MaxOperationHistory = 64;
        private static readonly List<WeakReference<SaveSystem>> Instances = new();
        private readonly int _owner = Thread.CurrentThread.ManagedThreadId;
        private readonly LocalSaveStorage _storage;
        private readonly SaveBindings _global = new();
        private readonly List<SaveOperationRecord> _history = new();
        private readonly ISaveSceneLoader _sceneLoader;
        private readonly int _automaticSlots;
        private Task _tail = Task.CompletedTask;
        private long _session;
        private JObject _previousGlobal = new();
        private JObject _scenes = new();
        private SaveSceneRoot _scene;
        private string _lastSceneId;

        public string DirectoryPath { get; }
        public SettingsStore Settings { get; }
        public SaveMigrations Migrations { get; } = new();
        public string CampaignId { get; private set; } = NewCampaign();
        public string ActiveSlotId { get; private set; }
        public string ActiveSceneId => _scene ? _scene.SceneId : null;
        public string Operation { get; private set; }
        public int PendingOperations { get; private set; }
        public string LastOperation { get; private set; }
        public SaveError LastError { get; private set; }
        public string LastMessage { get; private set; }
        public bool RestoreRequired { get; private set; }
        public IReadOnlyList<string> Participants => _global.Ids;
        public IReadOnlyList<SaveOperationRecord> OperationHistory => _history;

        public event Action<SaveOperationRecord> OperationCompleted;
        public static event Action<SaveSystem> SystemRegistered;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDiagnostics()
        {
            lock (Instances)
                Instances.Clear();
        }

        public SaveSystem(string directory = null, ISaveSceneLoader sceneLoader = null, int automaticSlots = 3)
        {
            RequireMainThread();
            if (automaticSlots < 1)
                throw new ArgumentOutOfRangeException(nameof(automaticSlots));
            DirectoryPath = Path.GetFullPath(directory ?? SavePaths.DefaultDirectory);
            _storage = new LocalSaveStorage(DirectoryPath);
            Settings = new SettingsStore(DirectoryPath);
            _sceneLoader = sceneLoader;
            _automaticSlots = automaticSlots;
            lock (Instances)
            {
                Instances.RemoveAll(reference => !reference.TryGetTarget(out _));
                Instances.Add(new WeakReference<SaveSystem>(this));
            }
            try { SystemRegistered?.Invoke(this); }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        public void ClearOperationHistory()
        {
            RequireMainThread();
            _history.Clear();
        }

        public static IReadOnlyList<SaveSystem> GetLiveSystems()
        {
            lock (Instances)
            {
                var result = new List<SaveSystem>();
                Instances.RemoveAll(reference =>
                {
                    if (!reference.TryGetTarget(out var system))
                        return true;
                    result.Add(system);
                    return false;
                });
                return result;
            }
        }

        public IDisposable Register<T>(ISaveable<T> participant)
        {
            RequireMainThread();
            return _global.Register(participant);
        }

        public Task<SaveResult<SaveSlot>> SaveAsync(string slotId, string displayName = null)
        {
            SaveDocument.ValidateSlotId(slotId);
            if (slotId.StartsWith("auto-", StringComparison.Ordinal))
                throw new ArgumentException("The auto- prefix is reserved for automatic slots.", nameof(slotId));
            return Enqueue("Save", slotId, true, () => SaveCore(slotId, displayName, false));
        }

        public Task<SaveResult<SaveSlot>> SaveAutomaticAsync(string displayName = null) =>
            Enqueue("Auto Save", null, true, () => SaveAutomaticCore(displayName));

        /// <summary>
        /// Applies a change immediately before capture and rolls it back on failure before the queue advances.
        /// Returning false from tryApply skips the save and requires the state to be unchanged.
        /// Callbacks must not synchronously wait for work on this save queue.
        /// </summary>
        public Task<SaveResult<SaveSlot>> SaveAutomaticWithChangeAsync(string displayName, Func<bool> tryApply, Action rollback) =>
            SaveAutomaticWithChangeAsync(displayName, tryApply, rollback, null);

        /// <summary>
        /// Runs onCommitted after a successful write and before the next queued operation.
        /// Callbacks must not synchronously wait for work on this save queue.
        /// </summary>
        public Task<SaveResult<SaveSlot>> SaveAutomaticWithChangeAsync(
            string displayName, Func<bool> tryApply, Action rollback, Action onCommitted)
        {
            if (tryApply == null)
                throw new ArgumentNullException(nameof(tryApply));
            if (rollback == null)
                throw new ArgumentNullException(nameof(rollback));

            return Enqueue("Auto Save", null, true, async () =>
            {
                EnsureUsable();
                SaveResult<SaveSlot> result;
                try
                {
                    if (!tryApply())
                        return new SaveResult<SaveSlot>(SaveError.InvalidData, "The change could not be applied.");

                    result = await SaveAutomaticCore(displayName);
                }
                catch
                {
                    InvokeSaveChangeCallback(rollback);
                    throw;
                }

                InvokeSaveChangeCallback(result.Success ? onCommitted : rollback);
                return result;
            });
        }

        private static void InvokeSaveChangeCallback(Action callback)
        {
            try { callback?.Invoke(); }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        private Task<SaveResult<SaveSlot>> SaveAutomaticCore(string displayName) =>
            SaveCore($"auto-{CampaignId}-{Guid.NewGuid():N}", displayName, true);

        public Task<SaveResult<SaveSlot>> LoadAsync(string slotId)
        {
            SaveDocument.ValidateSlotId(slotId);
            return Enqueue("Load", slotId, false, async () =>
            {
                var (document, slot) = await Task.Run(() => _storage.Read(slotId));
                var global = SaveDocument.Object(document, "global");
                var world = SaveDocument.Object(document, "world");
                var scenes = SaveDocument.Object(world, "scenes");
                var sceneId = (string)world["activeScene"];
                EnsureSceneCanOpen(sceneId);
                var prepared = _global.Prepare(global, Migrations);
                await ReplaceSession(slot.CampaignId, slot.Id, global, scenes, sceneId, prepared);
                return new SaveResult<SaveSlot>(slot, slot.FromBackup ? "Loaded the last valid backup." : null);
            });
        }

        public Task<SaveResult<bool>> StartNewGameAsync(string initialSceneId = null) =>
            Enqueue("New Game", null, false, async () =>
            {
                string sceneId = initialSceneId ?? ActiveSceneId ?? _lastSceneId;
                EnsureSceneCanOpen(sceneId);
                var global = new JObject();
                var prepared = _global.Prepare(global, Migrations);
                await ReplaceSession(NewCampaign(), null, global, new JObject(), sceneId, prepared);
                return new SaveResult<bool>(true);
            });

        public Task<SaveResult<bool>> SwitchSceneAsync(string sceneId)
        {
            if (string.IsNullOrWhiteSpace(sceneId))
                throw new ArgumentException("A scene requires a stable ID.", nameof(sceneId));
            return Enqueue("Switch Scene", sceneId, true, async () =>
            {
                EnsureUsable();
                EnsureSceneCanOpen(sceneId);
                if (ActiveSceneId == sceneId)
                    return new SaveResult<bool>(true);

                var scenes = CaptureScenes();
                await ApplyWorld(sceneId, scenes, _global.PrepareReferences());
                _scenes = scenes;
                return new SaveResult<bool>(true);
            });
        }

        public Task<SaveResult<bool>> ActivateInitialSceneAsync(SaveSceneRoot root)
        {
            if (!root)
                throw new ArgumentNullException(nameof(root));
            return Enqueue("Activate Scene", root.SceneId, true, () =>
            {
                EnsureUsable();
                if (_scene)
                    throw new SaveFailure(SaveError.InvalidData, "A save scene is already active.");
                EnsureSceneCanOpen(root.SceneId);
                try
                {
                    _lastSceneId = root.SceneId;
                    ApplyPreparedScene(root, _scenes, _global.PrepareReferences());
                    _scene = root;
                    return Task.FromResult(new SaveResult<bool>(true));
                }
                catch
                {
                    root.Suspend();
                    RestoreRequired = true;
                    throw;
                }
            });
        }

        public Task<SaveResult<IReadOnlyList<SaveSlot>>> ListSlotsAsync() =>
            Enqueue("List Slots", null, false, async () =>
                new SaveResult<IReadOnlyList<SaveSlot>>(await Task.Run(_storage.List)));

        public Task<SaveResult<bool>> DeleteAsync(string slotId)
        {
            SaveDocument.ValidateSlotId(slotId);
            return Enqueue("Delete", slotId, false, async () =>
            {
                await Task.Run(() => _storage.Delete(slotId));
                if (ActiveSlotId == slotId)
                    ActiveSlotId = null;
                return new SaveResult<bool>(true);
            });
        }

        public SaveResult<string> InspectLive()
        {
            RequireMainThread();
            if (PendingOperations != 0 || RestoreRequired)
                return new SaveResult<string>(SaveError.RestoreRequired, "Live inspection requires an idle, usable session.");

            try
            {
                var slot = MakeSlot(ActiveSlotId, "Live preview", false);
                return new SaveResult<string>(Capture(slot).ToString(Formatting.Indented));
            }
            catch (Exception error)
            {
                return Failure<string>(error);
            }
        }

        private async Task<SaveResult<SaveSlot>> SaveCore(string id, string displayName, bool automatic)
        {
            EnsureUsable();
            if (_sceneLoader != null && !_scene)
                throw new SaveFailure(SaveError.InvalidData, "Activate a save scene before saving world progress.");
            var slot = MakeSlot(id, displayName ?? id, automatic);
            var document = Capture(slot);
            await Task.Run(() => _storage.Commit(id, document));
            _previousGlobal = SaveDocument.Object(document, "global");
            ActiveSlotId = slot.Id;

            string warning = null;
            if (automatic)
            {
                try
                {
                    await Task.Run(() =>
                    {
                        foreach (var old in _storage.List()
                            .Where(item => item.IsAutomatic && item.CampaignId == slot.CampaignId && item.Id != id)
                            .Skip(_automaticSlots - 1))
                            _storage.Delete(old.Id);
                    });
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SaveFailure)
                {
                    warning = $"The new slot was committed, but rotation could not finish: {error.Message}";
                }
            }

            return new SaveResult<SaveSlot>(slot, warning);
        }

        private JObject Capture(SaveSlot slot)
        {
            var global = _global.Capture(_previousGlobal);
            return SaveDocument.Create(slot, global, ActiveSceneId, CaptureScenes());
        }

        private JObject CaptureScenes()
        {
            if (!_scene && !ReferenceEquals(_scene, null))
                throw new SaveFailure(SaveError.CaptureFailed, "The save scene was unloaded outside WWSave.");

            var scenes = (JObject)_scenes.DeepClone();
            if (_scene)
                scenes[_scene.SceneId] = _scene.Capture();
            return scenes;
        }

        private SaveSlot MakeSlot(string id, string name, bool automatic) =>
            new SaveSlot
            {
                Id = id,
                DisplayName = name,
                CampaignId = CampaignId,
                SavedAtUtc = DateTimeOffset.UtcNow,
                IsAutomatic = automatic,
                FormatVersion = SaveDocument.Version
            };

        private async Task ReplaceSession(string campaignId, string slotId, JObject global, JObject scenes,
            string sceneId, PreparedRestore[] prepared)
        {
            _session++;
            await ApplyWorld(sceneId, scenes, prepared);
            CampaignId = campaignId;
            ActiveSlotId = slotId;
            _previousGlobal = global;
            _scenes = scenes;
        }

        private async Task ApplyWorld(string sceneId, JObject scenes, PreparedRestore[] global)
        {
            SaveSceneRoot next = null;
            try
            {
                if (_scene)
                    _scene.Suspend();

                if (sceneId != null)
                {
                    next = await _sceneLoader.OpenAsync(sceneId);
                    if (!next || next.SceneId != sceneId)
                        throw new SaveFailure(SaveError.RestoreFailed, $"The loader did not return a root for '{sceneId}'.");
                    ApplyPreparedScene(next, scenes, global);
                }
                else
                {
                    ApplyPrepared(global, EmptyResolver.Instance);
                }

                _scene = next;
                _lastSceneId = sceneId;
                RestoreRequired = false;
            }
            catch (Exception error)
            {
                if (next)
                    next.Suspend();
                RestoreRequired = true;
                if (error is SaveFailure)
                    throw;
                throw new SaveFailure(SaveError.RestoreFailed, error.Message, error);
            }
        }

        private void ApplyPreparedScene(SaveSceneRoot root, JObject scenes, PreparedRestore[] global)
        {
            root.Initialize();
            var token = scenes[root.SceneId];
            if (token != null && token is not JObject)
                throw new SaveFailure(SaveError.InvalidData, $"Scene '{root.SceneId}' has invalid data.");
            var local = root.ReconcileAndPrepare(token as JObject, Migrations);
            ApplyPrepared(global.Concat(local).ToArray(), root);
            root.Activate();
        }

        private static void ApplyPrepared(PreparedRestore[] participants, ISaveReferenceResolver resolver)
        {
            foreach (var item in participants)
                item.Apply();
            foreach (var item in participants)
                item.Resolve(resolver);
            foreach (var item in participants)
                item.Complete();
        }

        private void EnsureSceneCanOpen(string sceneId)
        {
            if (sceneId != null && (_sceneLoader == null || string.IsNullOrWhiteSpace(sceneId)))
                throw new SaveFailure(SaveError.InvalidData, "A scene loader and a valid scene ID are required.");
            if (sceneId == null && _scene)
                throw new SaveFailure(SaveError.InvalidData, "This slot does not contain a scene for the active world.");
        }

        private void EnsureUsable()
        {
            if (RestoreRequired)
                throw new SaveFailure(SaveError.RestoreRequired, "Load a valid slot or start a new game before saving again.");
        }

        private Task<SaveResult<T>> Enqueue<T>(string operation, string slotId, bool sessionBound, Func<Task<SaveResult<T>>> action)
        {
            RequireMainThread();
            var previous = _tail;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _tail = completion.Task;
            PendingOperations++;
            return Execute(previous, completion, operation, slotId, sessionBound ? _session : null, action);
        }

        private async Task<SaveResult<T>> Execute<T>(Task previous, TaskCompletionSource<bool> completion,
            string operation, string slotId, long? session, Func<Task<SaveResult<T>>> action)
        {
            await previous;
            Operation = operation;
            var watch = Stopwatch.StartNew();
            SaveResult<T> result;
            try
            {
                result = session.HasValue && session.Value != _session
                    ? new SaveResult<T>(SaveError.SessionExpired, "This request belongs to a previous game session.")
                    : await action();
            }
            catch (Exception error)
            {
                result = Failure<T>(error);
            }
            watch.Stop();

            string resolvedSlotId = slotId;
            if (string.IsNullOrEmpty(resolvedSlotId) && result.Value is SaveSlot resultSlot)
                resolvedSlotId = resultSlot.Id;

            LastOperation = operation;
            LastError = result.Error;
            LastMessage = result.Message;
            Operation = null;
            PendingOperations--;

            var record = new SaveOperationRecord(
                DateTimeOffset.UtcNow, operation, resolvedSlotId, result.Error, result.Message, watch.Elapsed.TotalMilliseconds);
            if (_history.Count >= MaxOperationHistory)
                _history.RemoveAt(0);
            _history.Add(record);

            completion.SetResult(true);
            try { OperationCompleted?.Invoke(record); }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
            return result;
        }

        private static SaveResult<T> Failure<T>(Exception error)
        {
            var code = error switch
            {
                SaveFailure failure => failure.Error,
                IOException or UnauthorizedAccessException or NotSupportedException => SaveError.Storage,
                _ => SaveError.InvalidData
            };
            return new SaveResult<T>(code, error.Message);
        }

        private void RequireMainThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != _owner || SynchronizationContext.Current == null)
                throw new InvalidOperationException("Create and use SaveSystem on Unity's main thread.");
        }

        private static string NewCampaign() => Guid.NewGuid().ToString("N");

        private sealed class EmptyResolver : ISaveReferenceResolver
        {
            internal static readonly EmptyResolver Instance = new();
            public PersistentEntity FindEntity(string entityId) => null;
        }
    }
}
