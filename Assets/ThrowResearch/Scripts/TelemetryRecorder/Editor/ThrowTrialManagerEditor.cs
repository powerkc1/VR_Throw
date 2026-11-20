using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ThrowTrialManager))]
public class ThrowTrialManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var property = serializedObject.GetIterator();
        bool children = true;
        while (property.NextVisible(children))
        {
            children = false;
            using (new EditorGUI.DisabledScope(property.name == "m_Script" || (Application.isPlaying && property.name == "scenario")))
                EditorGUILayout.PropertyField(property, true);
        }
        serializedObject.ApplyModifiedProperties();
        EditorGUILayout.HelpBox("Scenario runs from top to bottom. Use + / - and drag handles to add, remove or reorder blocks. Each block selects an IThrowAlgorithm scene component and its own repetition count. An empty list retains the legacy single-algorithm session. Configure before Play; the session snapshots the list at start.", MessageType.Info);
        var scenario = serializedObject.FindProperty("scenario");
        for (int i = 0; i < scenario.arraySize; i++)
        {
            var block = scenario.GetArrayElementAtIndex(i);
            if (block.FindPropertyRelative("algorithm").objectReferenceValue is not IThrowAlgorithm || block.FindPropertyRelative("repetitions").intValue < 1)
                EditorGUILayout.HelpBox($"Block {i + 1}: select an IThrowAlgorithm component and set Repetitions >= 1.", MessageType.Error);
        }
        if (Application.isPlaying)
        {
            var manager = (ThrowTrialManager)target;
            EditorGUILayout.HelpBox($"{manager.Stage} | Block {manager.CurrentBlockIndex + 1}/{manager.BlockCount} | Block completed {manager.CompletedInBlock}/{manager.CurrentBlockRepetitions} | Total {manager.CompletedTrials}/{manager.TotalRepetitions}", MessageType.None);
            Repaint();
        }
    }
}
