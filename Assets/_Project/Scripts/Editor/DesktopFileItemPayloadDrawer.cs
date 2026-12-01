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

        private static readonly string[] EffectKinds = { "模型", "说话方式", "动作列表", "技能" };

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

            if (kind == ComputerFileKind.Archive)
            {
                AddField(content, property, nameof(DesktopFileItemPayload.ConsumeOnFeed), "投喂后消耗");
                AddField(content, property, nameof(DesktopFileItemPayload.FeedLine), "投喂反馈台词");
                var list = new VisualElement { name = "desktop-feed-effects" };
                list.style.marginTop = 9;
                content.Add(list);
                var effects = property.FindPropertyRelative(nameof(DesktopFileItemPayload.FeedEffects));
                DrawEffects(list, property.serializedObject, effects.propertyPath);
            }
        }

        private static void AddField(VisualElement parent, SerializedProperty property, string name, string label) =>
            parent.Add(new PropertyField(property.FindPropertyRelative(name), label));

        private static void DrawEffects(VisualElement list, SerializedObject serialized, string path)
        {
            list.Clear();
            var catalog = Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName);
            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            var title = new Label("投喂效果");
            title.style.flexGrow = 1;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            toolbar.Add(title);
            toolbar.Add(new Button(() =>
            {
                serialized.UpdateIfRequiredOrScript();
                var effects = serialized.FindProperty(path);
                int index = effects.arraySize++;
                var effect = effects.GetArrayElementAtIndex(index);
                effect.FindPropertyRelative(nameof(PetGrowthEffect.Kind)).enumValueIndex = 0;
                effect.FindPropertyRelative(nameof(PetGrowthEffect.TargetId)).stringValue = string.Empty;
                serialized.ApplyModifiedProperties();
                DrawEffects(list, serialized, path);
            }) { name = "feed-add", text = "添加效果" });
            list.Add(toolbar);

            if (catalog == null)
                list.Add(new HelpBox("当前项目缺少桌宠养成内容库。", HelpBoxMessageType.Warning));

            var entries = serialized.FindProperty(path);
            for (int i = 0; i < entries.arraySize; i++)
                list.Add(BuildEffectRow(list, serialized, path, i, catalog));
        }

        private static VisualElement BuildEffectRow(
            VisualElement list, SerializedObject serialized, string path, int index, DesktopPetGrowthCatalog catalog)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 3;

            var effect = serialized.FindProperty(path).GetArrayElementAtIndex(index);
            var kind = effect.FindPropertyRelative(nameof(PetGrowthEffect.Kind));
            var target = effect.FindPropertyRelative(nameof(PetGrowthEffect.TargetId));
            string kindPath = kind.propertyPath;
            string targetPath = target.propertyPath;

            var kindPicker = new DropdownField(new List<string>(EffectKinds), kind.enumValueIndex)
            {
                name = $"feed-kind-{index}",
                tooltip = "效果类别",
                style = { width = 93, flexShrink = 0 }
            };
            var targetHost = new VisualElement { style = { flexGrow = 1, minWidth = 0 } };
            RenderTarget(targetHost, serialized, targetPath, (PetGrowthEffectKind)kind.enumValueIndex, catalog, index);
            kindPicker.RegisterValueChangedCallback(evt =>
            {
                int selected = Array.IndexOf(EffectKinds, evt.newValue);
                serialized.UpdateIfRequiredOrScript();
                serialized.FindProperty(kindPath).enumValueIndex = selected;
                serialized.FindProperty(targetPath).stringValue = string.Empty;
                serialized.ApplyModifiedProperties();
                RenderTarget(targetHost, serialized, targetPath, (PetGrowthEffectKind)selected, catalog, index);
            });
            row.Add(kindPicker);
            row.Add(targetHost);
            row.Add(new Button(() =>
            {
                serialized.UpdateIfRequiredOrScript();
                serialized.FindProperty(path).DeleteArrayElementAtIndex(index);
                serialized.ApplyModifiedProperties();
                DrawEffects(list, serialized, path);
            }) { name = $"feed-remove-{index}", text = "移除" });
            return row;
        }

        private static void RenderTarget(VisualElement host, SerializedObject serialized, string path,
            PetGrowthEffectKind kind, DesktopPetGrowthCatalog catalog, int row)
        {
            host.Clear();
            string current = serialized.FindProperty(path).stringValue ?? string.Empty;
            var ids = new List<string> { string.Empty };
            var names = new Dictionary<string, string> { [string.Empty] = "请选择具体内容" };
            foreach (var option in GetOptions(catalog, kind))
            {
                if (option == null || string.IsNullOrWhiteSpace(option.Id) || names.ContainsKey(option.Id) ||
                    option is PetFormOption { IsReady: false })
                    continue;
                ids.Add(option.Id);
                names.Add(option.Id, string.IsNullOrWhiteSpace(option.Label) ? option.Id : option.Label);
            }

            if (!names.ContainsKey(current))
            {
                ids.Add(current);
                names.Add(current, "目标缺失");
            }

            string FormatLabel(string id) => names.TryGetValue(id ?? string.Empty, out string label) ? label : id;
            string FormatWithId(string id)
            {
                string label = FormatLabel(id);
                return string.IsNullOrEmpty(id) || label == id || !names.ContainsKey(id)
                    ? label : $"{label}  ·  {id}";
            }

            var picker = new PopupField<string>(null, ids, current, FormatLabel, FormatWithId)
            {
                name = $"feed-target-{row}",
                tooltip = FormatWithId(current)
            };
            picker.RegisterValueChangedCallback(evt =>
            {
                if (!names.ContainsKey(evt.newValue ?? string.Empty))
                    return;
                serialized.UpdateIfRequiredOrScript();
                serialized.FindProperty(path).stringValue = evt.newValue;
                serialized.ApplyModifiedProperties();
                picker.tooltip = FormatWithId(evt.newValue);
            });
            host.Add(picker);
        }

        private static IEnumerable<PetGrowthOption> GetOptions(DesktopPetGrowthCatalog catalog, PetGrowthEffectKind kind)
        {
            if (catalog == null)
                return Array.Empty<PetGrowthOption>();
            return kind switch
            {
                PetGrowthEffectKind.Form => catalog.Forms,
                PetGrowthEffectKind.SpeechStyle => catalog.SpeechStyles,
                PetGrowthEffectKind.ActionList => catalog.ActionLists,
                PetGrowthEffectKind.Skill => catalog.Skills,
                _ => Array.Empty<PetGrowthOption>()
            };
        }
    }
}
