using System;
using UnityEditor;
using UnityEngine;

namespace WWDialogue.Editor
{
    [CustomEditor(typeof(DialogueTriggerSource))]
    internal sealed class DialogueTriggerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var controllerProp = serializedObject.FindProperty("_controller");
            var modeProp = serializedObject.FindProperty("_mode");

            EditorGUILayout.PropertyField(controllerProp, new GUIContent("场景控制器 (可留空自动查找)"));
            EditorGUILayout.PropertyField(modeProp, new GUIContent("触发模式"));
            EditorGUILayout.Space(4);

            var mode = (DialogueTriggerMode)modeProp.enumValueIndex;
            switch (mode)
            {
                case DialogueTriggerMode.DirectConversation:
                    EditorGUILayout.HelpBox("适合拾取物品、调查道具、门/机关：直接绑定一段会话，无需去总库配事件键。", MessageType.None);
                    var convProp = serializedObject.FindProperty("_conversation");
                    EditorGUILayout.PropertyField(convProp, new GUIContent("会话资产"));
                    if (convProp.objectReferenceValue is DialogueConversation conv)
                    {
                        if (GUILayout.Button("在 WWDialogue 编辑器中打开此会话"))
                            DialogueEditorWindow.OpenConversation(conv);
                    }
                    DrawPlayOnceAndPriority();
                    break;

                case DialogueTriggerMode.InlineLines:
                    EditorGUILayout.HelpBox("零资产模式：直接在此物体上写 1~N 句轻量台词/旁白/吐槽，不会生成任何 .asset 文件。", MessageType.None);
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_inlineStyle"), new GUIContent("展示形式"));
                    if ((DialoguePresentationStyle)serializedObject.FindProperty("_inlineStyle").intValue == DialoguePresentationStyle.Custom)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("_inlineCustomStyleKey"), new GUIContent("自定义形式键"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_inlineBlocking"), new GUIContent("阻塞玩家操作"));
                    var autoProp = serializedObject.FindProperty("_inlineAutoAdvance");
                    EditorGUILayout.PropertyField(autoProp, new GUIContent("自动推进/消失"));
                    if (autoProp.boolValue)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("_inlineAutoDuration"), new GUIContent("停留秒数 (0=按字数估算)"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_inlineLines"), new GUIContent("内联台词列表"), true);
                    DrawPlayOnceAndPriority();
                    break;

                case DialogueTriggerMode.CharacterInteract:
                    EditorGUILayout.HelpBox("适合挂在 NPC 身上：走总库中该角色的互动规则池（按优先级/条件/权重挑选）。", MessageType.None);
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_character"), new GUIContent("目标角色 (可留空取 Actor)"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_actor"), new GUIContent("关联 Actor (可留空自动查找)"));
                    break;

                case DialogueTriggerMode.EventKey:
                    EditorGUILayout.HelpBox("触发总库中监听此事件键的剧情或事件对话。", MessageType.None);
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_eventKey"), new GUIContent("事件键"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_character"), new GUIContent("限定角色 (留空为公共剧情)"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_actor"), new GUIContent("发起 Actor (可选)"));
                    break;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("触发方式与空间锚点", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_worldAnchor"), new GUIContent("气泡/3D文字锚点 (留空用自身)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_clickToTalk"), new GUIContent("鼠标点击触发 (OnMouseDown)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_triggerOnApproach"), new GUIContent("玩家靠近触发 (TriggerEnter)"));

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("回调事件 (代码可直接调 Trigger())", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_onTriggered"), new GUIContent("开始播放时"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_onCompleted"), new GUIContent("播完最后一句时"));

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawPlayOnceAndPriority()
        {
            var playOnceProp = serializedObject.FindProperty("_playOnce");
            EditorGUILayout.PropertyField(playOnceProp, new GUIContent("仅首次触发 (记入存档进度)"));
            if (playOnceProp.boolValue)
            {
                var idProp = serializedObject.FindProperty("_triggerId");
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(idProp, new GUIContent("唯一进度 ID"));
                if (GUILayout.Button("生成", GUILayout.Width(48)))
                    idProp.stringValue = Guid.NewGuid().ToString("N");
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.PropertyField(serializedObject.FindProperty("_priority"), new GUIContent("优先级"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_interruptPolicy"), new GUIContent("冲突/打断策略"));
        }
    }
}
