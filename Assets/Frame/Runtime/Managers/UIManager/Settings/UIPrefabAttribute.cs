using System;

namespace WWFrame.Managers.UIManager
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class UIPrefabAttribute : Attribute
    {
        public string Key { get; }
        public string Group { get; set; } = string.Empty;
        public UIPrefabAttribute(string key) => Key = key;
    }
}
