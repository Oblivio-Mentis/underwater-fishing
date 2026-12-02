using System;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    [CustomEditor(typeof(WorldSoundBank))]
    internal sealed class WorldSoundBankInspector : UnityEditor.Editor
    {
        string filter = "";
        bool missingOnly;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "cues");
            EditorGUILayout.Space();
            filter = EditorGUILayout.TextField("Find event ID", filter);
            missingOnly = EditorGUILayout.Toggle("Empty clip slots", missingOnly);
            var cues = serializedObject.FindProperty("cues");
            for (int i = 0; i < cues.arraySize; i++)
            {
                var cue = cues.GetArrayElementAtIndex(i);
                var id = (WorldSound)cue.FindPropertyRelative("id").intValue;
                var clip = cue.FindPropertyRelative("clip");
                if (missingOnly && clip.objectReferenceValue || id.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    cue.isExpanded = EditorGUILayout.Foldout(cue.isExpanded, id.ToString(), true);
                    EditorGUILayout.PropertyField(clip, GUIContent.none);
                }
                if (!cue.isExpanded) continue;
                using (new EditorGUI.IndentLevelScope())
                {
                    var field = cue.Copy();
                    var end = field.GetEndProperty();
                    if (field.NextVisible(true))
                        do
                        {
                            if (SerializedProperty.EqualContents(field, end)) break;
                            if (field.name != "id" && field.name != "clip")
                                EditorGUILayout.PropertyField(field, true);
                        } while (field.NextVisible(false));
                }
            }
            serializedObject.ApplyModifiedProperties();
        }
    }
}
