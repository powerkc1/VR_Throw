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
            using (new EditorGUI.DisabledScope(property.name == "m_Script" || (Application.isPlaying && (property.name == "scenario" || property.name == "manualAlgorithmSelection"))))
                EditorGUILayout.PropertyField(property, true);
        }
        serializedObject.ApplyModifiedProperties();
        EditorGUILayout.HelpBox("Scenario runs from top to bottom. Use + / - and drag handles to add, remove or reorder blocks. Each block selects an IThrowAlgorithm scene component and its own repetition count. An empty list retains the legacy single-algorithm session. Configure before Play; the session snapshots the list at start. Manual Algorithm Selection ignores repetitions. A single FourWayThrowAlgorithm uses its own selector: right B short = R1, hold = V1, right stick click = V1 correction. Other manual scenarios keep the legacy short-B block cycling.", MessageType.Info);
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
            if (manager.IsFourWayManualSession)
                EditorGUILayout.HelpBox($"{manager.Stage} | 2x2 manual | Total {manager.CompletedTrials} | Unlimited", MessageType.None);
            else if (manager.IsManualSession)
                EditorGUILayout.HelpBox($"{manager.Stage} | Manual {manager.CurrentBlockIndex + 1}/{manager.BlockCount} | Condition completed {manager.CompletedInBlock} | Total {manager.CompletedTrials}", MessageType.None);
            else EditorGUILayout.HelpBox($"{manager.Stage} | Block {manager.CurrentBlockIndex + 1}/{manager.BlockCount} | Block completed {manager.CompletedInBlock}/{manager.CurrentBlockRepetitions} | Total {manager.CompletedTrials}/{manager.TotalRepetitions}", MessageType.None);
            Repaint();
        }
    }
}
