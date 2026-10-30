#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ThrowController))]
public sealed class ThrowControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var controller = (ThrowController)target;
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Factorial experiment presets", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Change only between trials. B/D use an UNVALIDATED provisional dynamic release model.", MessageType.Info);
        if (Application.isPlaying)
            EditorGUILayout.LabelField("Running", controller.ExperimentCondition);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("A: XRI/XRI")) Apply(0, 0);
            if (GUILayout.Button("B: R1/XRI")) Apply(1, 0);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("C: XRI/V1")) Apply(0, 1);
            if (GUILayout.Button("D: R1/V1")) Apply(1, 1);
        }
    }

    private void Apply(int release, int velocity)
    {
        var controller = (ThrowController)target;
        if (Application.isPlaying)
        {
            controller.SetAlgorithms((ReleaseModelKind)release, (VelocityModelKind)velocity);
            EditorUtility.SetDirty(controller);
        }
        else
        {
            serializedObject.Update();
            serializedObject.FindProperty("releaseAlgorithm").enumValueIndex = release;
            serializedObject.FindProperty("velocityAlgorithm").enumValueIndex = velocity;
            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
