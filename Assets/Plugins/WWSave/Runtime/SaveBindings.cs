using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WWSave
{
    public sealed class SaveMigrations
    {
        private readonly Dictionary<(string id, int version), Func<JToken, JToken>> _steps = new();

        public void Register(string saveId, int fromVersion, Func<JToken, JToken> migrate)
        {
            if (string.IsNullOrWhiteSpace(saveId))
                throw new ArgumentException("A migration requires a save ID.", nameof(saveId));
            if (fromVersion < 1)
                throw new ArgumentOutOfRangeException(nameof(fromVersion));
            if (migrate == null)
                throw new ArgumentNullException(nameof(migrate));
            _steps.Add((saveId, fromVersion), migrate);
        }

        internal JToken Upgrade(string id, int from, int to, JToken token)
        {
            if (from > to)
                throw new SaveFailure(SaveError.IncompatibleVersion, $"'{id}' uses version {from}; this game supports version {to}.");
            if (from == to)
                return token;

            var copy = token.DeepClone();
            for (int version = from; version < to; version++)
            {
                if (!_steps.TryGetValue((id, version), out var step))
                    throw new SaveFailure(SaveError.IncompatibleVersion, $"'{id}' is missing migration {version} → {version + 1}.");
                try
                {
                    copy = step(copy) ?? throw new InvalidOperationException("The migration returned null.");
                }
                catch (Exception error)
                {
                    throw new SaveFailure(SaveError.InvalidData, $"Migration for '{id}' version {version} failed.", error);
                }
            }

            return copy;
        }
    }

    public sealed class SaveBindings
    {
        private readonly Dictionary<string, Binding> _items = new(StringComparer.Ordinal);

        public IDisposable Register<T>(ISaveable<T> participant)
        {
            if (participant == null)
                throw new ArgumentNullException(nameof(participant));
            var id = participant.SaveId;
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A save participant needs a stable ID.", nameof(participant));
            if (_items.ContainsKey(id))
                throw new ArgumentException($"Save participant '{id}' is already registered in this scope.", nameof(participant));
            var binding = new Binding<T>(id, participant);
            _items.Add(id, binding);
            return new Registration(_items, id, binding);
        }

        internal string[] Ids => _items.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray();

        internal JObject Capture(JObject previous = null)
        {
            var blocks = previous == null ? new JObject() : (JObject)previous.DeepClone();
            foreach (var binding in _items.Values.ToArray())
                blocks[binding.Id] = binding.Capture();
            return blocks;
        }

        internal PreparedRestore[] Prepare(JObject source, SaveMigrations migrations) =>
            _items.Values.Select(binding => binding.Prepare(source[binding.Id], migrations)).ToArray();

        internal PreparedRestore[] PrepareReferences() =>
            _items.Values.Select(binding => binding.PrepareReferences()).ToArray();

        private abstract class Binding
        {
            internal string Id { get; }
            protected Binding(string id) => Id = id;
            internal abstract JObject Capture();
            internal abstract PreparedRestore Prepare(JToken state, SaveMigrations migrations);
            internal abstract PreparedRestore PrepareReferences();
        }

        private sealed class Binding<T> : Binding
        {
            private readonly ISaveable<T> _target;
            private readonly int _version;
            private readonly JToken _initial;

            internal Binding(string id, ISaveable<T> target) : base(id)
            {
                _target = target;
                _version = (target as IVersionedSaveable)?.DataVersion ?? 1;
                if (_version < 1)
                    throw new ArgumentException($"'{id}' must use a positive data version.", nameof(target));
                _initial = CaptureData();
            }

            internal override JObject Capture() => new JObject { ["version"] = _version, ["data"] = CaptureData() };

            internal override PreparedRestore PrepareReferences() => new PreparedRestore(Id, null, _target);

            private JToken CaptureData()
            {
                try
                {
                    return SaveDocument.ToToken(_target.CaptureState());
                }
                catch (Exception error)
                {
                    throw new SaveFailure(SaveError.CaptureFailed, $"'{Id}' could not be captured: {error.Message}", error);
                }
            }

            internal override PreparedRestore Prepare(JToken state, SaveMigrations migrations)
            {
                T value;
                try
                {
                    var data = _initial;
                    if (state != null)
                    {
                        if (state is not JObject block || block["data"] == null)
                            throw new SaveFailure(SaveError.InvalidData, $"'{Id}' has an invalid data block.");
                        data = migrations.Upgrade(Id, SaveDocument.PositiveInteger(block, "version"), _version, block["data"]);
                    }
                    value = data.ToObject<T>(SaveDocument.CreateSerializer());
                }
                catch (Exception error) when (error is JsonException || error is ArgumentException)
                {
                    throw new SaveFailure(SaveError.InvalidData, $"'{Id}' could not be deserialized.", error);
                }

                return new PreparedRestore(Id, () => _target.RestoreState(value), _target);
            }
        }

        private sealed class Registration : IDisposable
        {
            private readonly Dictionary<string, Binding> _items;
            private readonly string _id;
            private readonly Binding _binding;

            internal Registration(Dictionary<string, Binding> items, string id, Binding binding)
            {
                _items = items;
                _id = id;
                _binding = binding;
            }

            public void Dispose()
            {
                if (_items.TryGetValue(_id, out var current) && current == _binding)
                    _items.Remove(_id);
            }
        }
    }

    internal sealed class PreparedRestore
    {
        private readonly string _id;
        private readonly Action _apply;
        private readonly IReferenceRestorable _references;
        private readonly IPostRestorable _post;

        internal PreparedRestore(string id, Action apply, object target)
        {
            _id = id;
            _apply = apply;
            _references = target as IReferenceRestorable;
            _post = apply == null ? null : target as IPostRestorable;
        }

        internal void Apply()
        {
            if (_apply != null)
                Run(_apply);
        }
        internal void Resolve(ISaveReferenceResolver resolver)
        {
            if (_references != null)
                Run(() => _references.ResolveReferences(resolver));
        }

        internal void Complete()
        {
            if (_post != null)
                Run(_post.OnAfterRestore);
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error)
            {
                throw new SaveFailure(SaveError.RestoreFailed, $"'{_id}' could not be restored: {error.Message}", error);
            }
        }
    }
}
