using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DesktopGame.Editor
{
    [CustomPropertyDrawer(typeof(DesktopFileItemPayload))]
    public sealed class DesktopFileItemPayloadDrawer : PropertyDrawer
    {
        private static readonly string[] Extensions =
        {
            ComputerFileExtensions.Zip, ComputerFileExtensions.Txt, ComputerFileExtensions.Story,
            ComputerFileExtensions.Md, ComputerFileExtensions.Img, ComputerFileExtensions.Png,
            ComputerFileExtensions.Jpg, ComputerFileExtensions.Mp4, ComputerFileExtensions.Vid,
            ComputerFileExtensions.Fbx, ComputerFileExtensions.Act, ComputerFileExtensions.Mat,
            ComputerFileExtensions.Err
        };

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var serialized = property.serializedObject;
            string path = property.propertyPath;
            var root = new VisualElement();
            var content = new VisualElement();
            var extension = property.FindPropertyRelative(nameof(DesktopFileItemPayload.Extension));
            var choices = new List<string>(Extensions);
            if (!choices.Contains(extension.stringValue))
                choices.Add(extension.stringValue);
            var format = new DropdownField("文件后缀", choices, extension.stringValue) { name = "desktop-file-extension" };
            format.RegisterValueChangedCallback(evt =>
            {
                serialized.UpdateIfRequiredOrScript();
                var selected = serialized.FindProperty(path);
                selected.FindPropertyRelative(nameof(DesktopFileItemPayload.Extension)).stringValue = evt.newValue;
                serialized.ApplyModifiedProperties();
                DrawContent(content, serialized.FindProperty(path));
                content.Bind(serialized);
            });
            root.Add(format);
            root.Add(content);
            DrawContent(content, property);
            return root;
        }

        private static void DrawContent(VisualElement content, SerializedProperty property)
        {
            content.Unbind();
            content.Clear();

            var kind = ComputerFileExtensions.ResolveKind(
                property.FindPropertyRelative(nameof(DesktopFileItemPayload.Extension)).stringValue);
            if (kind is ComputerFileKind.Text or ComputerFileKind.Story)
                AddField(content, property, nameof(DesktopFileItemPayload.Text), "文本内容");

            Type assetType = DesktopFileItemPayload.AssetTypeFor(kind);
            if (assetType != null)
            {
                content.Add(new ObjectField("文件资产")
                {
                    objectType = assetType,
                    allowSceneObjects = false,
                    bindingPath = property.FindPropertyRelative(nameof(DesktopFileItemPayload.Asset)).propertyPath
                });
            }

            AddField(content, property, nameof(DesktopFileItemPayload.BuiltInFileId), "关联内置文件 ID（可选）");
            AddField(content, property, nameof(DesktopFileItemPayload.ImageKey), "关联图片 Key（可选）");
            AddField(content, property, nameof(DesktopFileItemPayload.IconTintColor), "图标染色");
            AddField(content, property, nameof(DesktopFileItemPayload.UseAccentAsBadgeColor), "角标使用主题色");
            AddField(content, property, nameof(DesktopFileItemPayload.AccentColor), "主题色");
            AddField(content, property, nameof(DesktopFileItemPayload.CustomBadgeText), "自定义角标文本");

            if (kind == ComputerFileKind.Text)
                AddField(content, property, nameof(DesktopFileItemPayload.SpecialTxt), "特殊 .txt 编译校验（可选）");
        }

        private static void AddField(VisualElement parent, SerializedProperty property, string name, string label)
        {
            var rel = property.FindPropertyRelative(name);
            if (rel != null)
                parent.Add(new PropertyField(rel, label));
        }
    }
}
