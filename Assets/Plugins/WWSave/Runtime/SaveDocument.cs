using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WWSave
{
    internal static class SaveDocument
    {
        internal const int Version = 1;
        private const int MaximumDepth = 128;
        private const string Prefix = "{\"checksum\":\"";
        private const string Separator = "\",\"payload\":\n";
        private const string Suffix = "\n}\n";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex SlotId = new Regex(@"\A[a-z0-9][a-z0-9_-]{0,95}\z",
            RegexOptions.CultureInvariant);

        internal static bool IsSlotId(string id) => id != null && SlotId.IsMatch(id);

        internal static void ValidateSlotId(string id)
        {
            if (!IsSlotId(id))
                throw new ArgumentException("Use 1–96 lowercase letters, digits, underscores or hyphens for a slot ID.", nameof(id));
        }

        internal static JObject Create(SaveSlot slot, JObject global, string activeScene, JObject scenes) =>
            new JObject
            {
                ["formatVersion"] = Version,
                ["slot"] = new JObject
                {
                    ["id"] = slot.Id,
                    ["displayName"] = slot.DisplayName,
                    ["campaignId"] = slot.CampaignId,
                    ["savedAtUtc"] = slot.SavedAtUtc.ToString("O", CultureInfo.InvariantCulture),
                    ["automatic"] = slot.IsAutomatic
                },
                ["global"] = global,
                ["world"] = new JObject { ["activeScene"] = activeScene, ["scenes"] = scenes }
            };

        internal static SaveSlot ReadSlot(JObject document, string expectedId)
        {
            int version = PositiveInteger(document, "formatVersion");
            if (version != Version)
                throw new SaveFailure(SaveError.IncompatibleVersion, $"Save format {version} is unsupported.");

            var meta = Object(document, "slot");
            var slot = new SaveSlot
            {
                Id = String(meta, "id"),
                DisplayName = String(meta, "displayName", true),
                CampaignId = String(meta, "campaignId"),
                FormatVersion = version
            };
            if (slot.Id != expectedId || !Guid.TryParseExact(slot.CampaignId, "N", out _) ||
                !DateTimeOffset.TryParseExact(String(meta, "savedAtUtc"), "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time) ||
                meta["automatic"]?.Type != JTokenType.Boolean)
                throw new SaveFailure(SaveError.InvalidData, "The save slot metadata is invalid.");
            slot.SavedAtUtc = time;
            slot.IsAutomatic = (bool)meta["automatic"];
            Object(document, "global");
            var world = Object(document, "world");
            Object(world, "scenes");
            var active = world["activeScene"];
            if (active == null || active.Type != JTokenType.Null && active.Type != JTokenType.String)
                throw new SaveFailure(SaveError.InvalidData, "The active scene is invalid.");
            return slot;
        }

        internal static JObject Object(JObject parent, string key) =>
            parent[key] as JObject ?? throw new SaveFailure(SaveError.InvalidData, $"'{key}' must be a JSON object.");

        internal static string String(JObject parent, string key, bool allowEmpty = false)
        {
            if (parent[key]?.Type != JTokenType.String || !allowEmpty && string.IsNullOrWhiteSpace((string)parent[key]))
                throw new SaveFailure(SaveError.InvalidData, $"'{key}' must be a string.");
            return (string)parent[key];
        }

        internal static int PositiveInteger(JObject parent, string key)
        {
            if (parent[key]?.Type != JTokenType.Integer ||
                !int.TryParse(parent[key].ToString(Formatting.None), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var value) || value < 1)
                throw new SaveFailure(SaveError.InvalidData, $"'{key}' must be a positive integer.");
            return value;
        }

        internal static byte[] Encode(JObject document)
        {
            ValidateDepth(document, 1);
            string payload = document.ToString(Formatting.Indented).Replace("\r\n", "\n");
            return Utf8.GetBytes(Prefix + Hash(payload) + Separator + payload + Suffix);
        }

        internal static JObject Decode(byte[] bytes)
        {
            try
            {
                var file = Utf8.GetString(bytes);
                int start = Prefix.Length + 64;
                if (file.Length <= start + Separator.Length + Suffix.Length ||
                    !file.StartsWith(Prefix, StringComparison.Ordinal) ||
                    string.CompareOrdinal(file, start, Separator, 0, Separator.Length) != 0 ||
                    !file.EndsWith(Suffix, StringComparison.Ordinal))
                    throw new SaveFailure(SaveError.Corrupt, "The save file header is invalid.");

                var payload = file.Substring(start + Separator.Length,
                    file.Length - start - Separator.Length - Suffix.Length);
                if (file.Substring(Prefix.Length, 64) != Hash(payload))
                    throw new SaveFailure(SaveError.Corrupt, "The save file checksum does not match.");

                using var reader = new JsonTextReader(new StringReader(payload))
                {
                    DateParseHandling = DateParseHandling.None,
                    MaxDepth = MaximumDepth
                };
                var obj = JObject.Load(reader, new JsonLoadSettings
                {
                    DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                });
                if (reader.Read())
                    throw new SaveFailure(SaveError.Corrupt, "The payload contains trailing content.");
                return obj;
            }
            catch (Exception error) when (error is JsonException || error is DecoderFallbackException)
            {
                throw new SaveFailure(SaveError.Corrupt, "The save file could not be decoded.", error);
            }
        }

        private static string Hash(string payload)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Utf8.GetBytes(payload));
            return string.Concat(bytes.Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
        }

        private static void ValidateDepth(JToken token, int depth)
        {
            if (token is not JContainer container)
                return;
            if (depth > MaximumDepth)
                throw new SaveFailure(SaveError.InvalidData, "The save contains too many nested objects or arrays.");
            foreach (var child in container)
                ValidateDepth(child, depth + (child is JObject or JArray ? 1 : 0));
        }

        internal static JsonSerializer CreateSerializer() => JsonSerializer.Create(new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            Culture = CultureInfo.InvariantCulture,
            MaxDepth = MaximumDepth,
            Converters = { new UnityObjectRejection() }
        });

        private sealed class UnityObjectRejection : JsonConverter
        {
            public override bool CanConvert(Type type) => typeof(UnityEngine.Object).IsAssignableFrom(type);

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) =>
                throw new JsonSerializationException("Save DTOs must store a stable ID instead of a Unity object.");

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue,
                JsonSerializer serializer) =>
                throw new JsonSerializationException("Save DTOs must store a stable ID instead of a Unity object.");
        }

        internal static JToken ToToken<T>(T value) => value is null
            ? JValue.CreateNull()
            : JToken.FromObject(value, CreateSerializer());
    }
}
