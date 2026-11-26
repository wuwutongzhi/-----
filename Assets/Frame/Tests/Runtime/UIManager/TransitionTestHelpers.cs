using System;
using System.Reflection;
using UnityEngine;

// 全局命名空间（与现有 PlayMode 测试惯例一致）
public static class TransitionTestHelpers
{
    // private [SerializeField] 字段注入
    public static void SetPrivate(object target, string field, object value)
    {
        var f = target.GetType().GetField(field,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new ArgumentException($"field not found: {field}");
        f.SetValue(target, value);
    }

    // 创建 RectTransform 节点（+ 额外组件）
    public static GameObject NewUINode(string name, params Type[] extra)
    {
        var go = new GameObject(name, typeof(RectTransform));
        foreach (var t in extra) go.AddComponent(t);
        return go;
    }
}
