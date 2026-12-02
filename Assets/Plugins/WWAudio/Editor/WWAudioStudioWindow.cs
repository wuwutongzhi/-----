using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace WWAudio.Editor
{
    internal static class EditorAudioPreviewer
    {
        private static readonly Type AudioUtilType = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        private static readonly MethodInfo PlayPreviewClipMethod = AudioUtilType?.GetMethod(
            "PlayPreviewClip",
            BindingFlags.Static | BindingFlags.Public,
            null,
            new[] { typeof(AudioClip), typeof(int), typeof(bool) },
            null);
        private static readonly MethodInfo StopAllPreviewClipsMethod = AudioUtilType?.GetMethod(
            "StopAllPreviewClips",
            BindingFlags.Static | BindingFlags.Public);

        public static void Play(AudioClip clip)
        {
            if (clip == null)
                return;
            StopAll();
            PlayPreviewClipMethod?.Invoke(null, new object[] { clip, 0, false });
        }

        public static void StopAll()
        {
            StopAllPreviewClipsMethod?.Invoke(null, null);
        }
    }

    [CustomEditor(typeof(AudioDatabase))]
    public sealed class AudioDatabaseEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var db = (AudioDatabase)target;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("打开 WWAudio Studio (试听 / 校验)", GUILayout.Height(30f)))
                    WWAudioStudioWindow.Open(db);

                if (GUILayout.Button("停止试听", GUILayout.Width(84f), GUILayout.Height(30f)))
                    EditorAudioPreviewer.StopAll();
            }

            var issues = db.Validate();
            if (issues.Count > 0)
            {
                int errors = 0;
                int warnings = 0;
                foreach (var issue in issues)
                {
                    if (issue.Severity == AudioValidationSeverity.Error) errors++;
                    else warnings++;
                }

                EditorGUILayout.HelpBox(
                    $"静态校验发现 {errors} 个错误、{warnings} 个警告，请打开 WWAudio Studio 查看详情。",
                    errors > 0 ? MessageType.Error : MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox($"共 {db.Cues.Count} 条 AudioCue，静态校验通过。", MessageType.Info);
            }

            EditorGUILayout.Space(4f);
            DrawDefaultInspector();
        }
    }

    public sealed class WWAudioStudioWindow : EditorWindow
    {
        private AudioDatabase _database;
        private SerializedObject _serializedDb;
        private string _search = string.Empty;
        private int _selectedIndex = -1;
        private int _lastPreviewClipIndex = -1;
        private Vector2 _listScroll;
        private Vector2 _detailScroll;
        private List<AudioValidationIssue> _lastValidation;

        [MenuItem("WW/Audio/音频编辑器 (WWAudio Studio)", false, 200)]
        public static void OpenEmpty()
        {
            var win = GetWindow<WWAudioStudioWindow>("WWAudio Studio");
            win.minSize = new Vector2(720f, 440f);
            win.TryAutoSelectDatabase();
            win.Show();
        }

        public static void Open(AudioDatabase database)
        {
            var win = GetWindow<WWAudioStudioWindow>("WWAudio Studio");
            win.minSize = new Vector2(720f, 440f);
            win.SetDatabase(database);
            win.Show();
        }

        [OnOpenAsset(1)]
        public static bool OnOpenAsset(int instanceId, int line)
        {
#if UNITY_6000_3_OR_NEWER
            var obj = EditorUtility.EntityIdToObject((EntityId)instanceId);
#else
            var obj = EditorUtility.InstanceIDToObject(instanceId);
#endif
            if (obj is AudioDatabase db)
            {
                Open(db);
                return true;
            }
            return false;
        }

        private void OnEnable()
        {
            if (_database == null)
                TryAutoSelectDatabase();
            else
                SetDatabase(_database);
        }

        private void OnDisable()
        {
            EditorAudioPreviewer.StopAll();
        }

        private void TryAutoSelectDatabase()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioDatabase");
            if (guids != null && guids.Length > 0)
            {
                var db = AssetDatabase.LoadAssetAtPath<AudioDatabase>(AssetDatabase.GUIDToAssetPath(guids[0]));
                if (db != null)
                    SetDatabase(db);
            }
        }

        private void SetDatabase(AudioDatabase db)
        {
            _database = db;
            _serializedDb = db != null ? new SerializedObject(db) : null;
            _selectedIndex = db != null && db.Cues.Count > 0 ? 0 : -1;
            _lastValidation = null;
        }

        private void OnGUI()
        {
            DrawToolbar();

            if (_database == null || _serializedDb == null)
            {
                EditorGUILayout.HelpBox("请选择或创建一个 AudioDatabase 资产（右键 Create → WWAudio → Audio Database）。", MessageType.Info);
                return;
            }

            _serializedDb.Update();

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawCueList();
                DrawCueDetail();
            }

            if (_serializedDb.ApplyModifiedProperties())
            {
                _database.InvalidateCache();
                EditorUtility.SetDirty(_database);
            }
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var picked = (AudioDatabase)EditorGUILayout.ObjectField(_database, typeof(AudioDatabase), false, GUILayout.Width(220f));
                if (picked != _database)
                    SetDatabase(picked);

                GUILayout.Space(8f);
                _search = GUILayout.TextField(_search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(140f));
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("+ 新建 Cue", EditorStyles.toolbarButton, GUILayout.Width(82f)) && _database != null)
                {
                    Undo.RecordObject(_database, "Add AudioCue");
                    _database.Cues.Add(new AudioCue { Id = $"Cue.{_database.Cues.Count + 1}", Category = "UI", Track = AudioTrack.Ui });
                    _database.InvalidateCache();
                    EditorUtility.SetDirty(_database);
                    _serializedDb = new SerializedObject(_database);
                    _selectedIndex = _database.Cues.Count - 1;
                }

                if (GUILayout.Button("校验", EditorStyles.toolbarButton, GUILayout.Width(52f)) && _database != null)
                    _lastValidation = _database.Validate();

                if (GUILayout.Button("■ 停止试听", EditorStyles.toolbarButton, GUILayout.Width(76f)))
                    EditorAudioPreviewer.StopAll();
            }
        }

        private void DrawCueList()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(270f)))
            {
                _listScroll = EditorGUILayout.BeginScrollView(_listScroll, EditorStyles.helpBox);

                for (int i = 0; i < _database.Cues.Count; i++)
                {
                    var cue = _database.Cues[i];
                    if (cue == null) continue;

                    if (!string.IsNullOrWhiteSpace(_search) &&
                        (cue.Id == null || cue.Id.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0) &&
                        (cue.Category == null || cue.Category.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0))
                    {
                        continue;
                    }

                    bool selected = i == _selectedIndex;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUI.backgroundColor = selected ? new Color(0.55f, 0.78f, 1f) : Color.white;
                        string label = $"[{cue.Track}] {(string.IsNullOrEmpty(cue.Id) ? "<未命名>" : cue.Id)}";
                        if (GUILayout.Button(label, EditorStyles.miniButtonLeft, GUILayout.Height(24f)))
                        {
                            _selectedIndex = i;
                            _lastPreviewClipIndex = -1;
                        }

                        GUI.backgroundColor = Color.white;
                        if (GUILayout.Button("▶", EditorStyles.miniButtonRight, GUILayout.Width(26f), GUILayout.Height(24f)))
                        {
                            var clip = cue.PickClip(ref _lastPreviewClipIndex);
                            EditorAudioPreviewer.Play(clip);
                        }
                    }
                }

                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawCueDetail()
        {
            using (new EditorGUILayout.VerticalScope())
            {
                _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);

                if (_lastValidation != null)
                {
                    if (_lastValidation.Count == 0)
                    {
                        EditorGUILayout.HelpBox("静态校验全部通过！", MessageType.Info);
                    }
                    else
                    {
                        foreach (var issue in _lastValidation)
                        {
                            EditorGUILayout.HelpBox(
                                $"[{issue.CueId}] {issue.Message}",
                                issue.Severity == AudioValidationSeverity.Error ? MessageType.Error : MessageType.Warning);
                        }
                    }
                }

                var cuesProp = _serializedDb.FindProperty("_cues");
                if (_selectedIndex >= 0 && _selectedIndex < cuesProp.arraySize)
                {
                    var elem = cuesProp.GetArrayElementAtIndex(_selectedIndex);
                    var cue = _database.Cues[_selectedIndex];

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"Cue 详情: {cue.Id}", EditorStyles.boldLabel);
                        if (GUILayout.Button("▶ 试听随机变体", GUILayout.Width(116f)))
                        {
                            var clip = cue.PickClip(ref _lastPreviewClipIndex);
                            EditorAudioPreviewer.Play(clip);
                        }
                        if (GUILayout.Button("删除", GUILayout.Width(52f)))
                        {
                            Undo.RecordObject(_database, "Delete AudioCue");
                            _database.Cues.RemoveAt(_selectedIndex);
                            _database.InvalidateCache();
                            EditorUtility.SetDirty(_database);
                            _serializedDb = new SerializedObject(_database);
                            _selectedIndex = Mathf.Clamp(_selectedIndex, 0, _database.Cues.Count - 1);
                            EditorGUILayout.EndScrollView();
                            return;
                        }
                    }

                    EditorGUILayout.Space(4f);
                    EditorGUILayout.PropertyField(elem, new GUIContent("AudioCue 配置"), includeChildren: true);
                }
                else
                {
                    EditorGUILayout.HelpBox("在左侧选择一个 AudioCue 进行编辑与试听。", MessageType.None);
                }

                EditorGUILayout.EndScrollView();
            }
        }
    }
}
