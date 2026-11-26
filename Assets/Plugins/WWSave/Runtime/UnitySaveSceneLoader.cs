using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WWSave
{
    public sealed class UnitySaveSceneLoader : ISaveSceneLoader
    {
        private readonly Dictionary<string, string> _paths = new(StringComparer.Ordinal);

        public UnitySaveSceneLoader(IReadOnlyDictionary<string, string> scenePaths)
        {
            if (scenePaths == null)
                throw new ArgumentNullException(nameof(scenePaths));
            foreach (var entry in scenePaths)
                _paths.Add(entry.Key, entry.Value);
        }

        public async Task<SaveSceneRoot> OpenAsync(string sceneId)
        {
            if (!_paths.TryGetValue(sceneId, out var path))
                throw new SaveFailure(SaveError.InvalidData, $"Scene ID '{sceneId}' is not configured.");
            var operation = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
            if (operation == null)
                throw new SaveFailure(SaveError.RestoreFailed, $"Could not open scene '{sceneId}'.");

            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.completed += _ => completion.TrySetResult(true);
            await completion.Task;
            var roots = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<SaveSceneRoot>(true)).ToArray();
            if (roots.Length != 1 || roots[0].SceneId != sceneId)
                throw new SaveFailure(SaveError.RestoreFailed, $"Scene '{sceneId}' must contain one matching SaveSceneRoot.");
            return roots[0];
        }
    }
}
