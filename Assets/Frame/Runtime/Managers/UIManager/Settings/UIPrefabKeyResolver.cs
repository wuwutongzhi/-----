using System;
using System.Collections.Generic;

namespace WWFrame.Managers.UIManager
{
    internal static class UIPrefabKeyResolver
    {
        private static readonly Dictionary<Type, UIPrefabAttribute> _cache = new();

        public static string Resolve(Type type) => GetRegistration(type).Key;

        public static UIPrefabAttribute GetRegistration(Type type)
        {
            if (_cache.TryGetValue(type, out var cached)) return cached;

            var attr = (UIPrefabAttribute)Attribute.GetCustomAttribute(type, typeof(UIPrefabAttribute));
            if (attr == null)
                throw new InvalidOperationException($"[UIManager] {type.Name} 上缺少 [UIPrefab] 特性。");

            _cache[type] = attr;
            return attr;
        }
    }
}
