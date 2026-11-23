using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(ThrowScenarioBlock))]
public class ThrowScenarioBlockDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
        EditorGUIUtility.singleLineHeight * 3 + EditorGUIUtility.standardVerticalSpacing * 2;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        var algorithm = property.FindPropertyRelative("algorithm");
        var repetitions = property.FindPropertyRelative("repetitions");
        var component = algorithm.objectReferenceValue as MonoBehaviour;
        EditorGUI.LabelField(line, label.text + (component == null ? " — Choose algorithm" : " — " + component.GetType().Name), EditorStyles.boldLabel);
        line.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
        var field = new Rect(line.x, line.y, line.width - 65, line.height);
        EditorGUI.PropertyField(field, algorithm, new GUIContent("Algorithm"));
        if (GUI.Button(new Rect(field.xMax + 3, line.y, 62, line.height), "Select"))
        {
            var menu = new GenericMenu();
            var owner = (Component)property.serializedObject.targetObject;
            string path = algorithm.propertyPath;
            menu.AddItem(new GUIContent("None"), component == null, () => Assign(owner, path, null));
            var candidates = owner.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .Where(c => c is IThrowAlgorithm).OrderBy(c => c.GetType().Name).ThenBy(c => c.gameObject.name);
            foreach (var candidate in candidates)
            {
                var selected = candidate;
                menu.AddItem(new GUIContent(candidate.GetType().Name + " / " + candidate.gameObject.name + " (" + candidate.GetInstanceID() + ")"),
                    candidate == component, () => Assign(owner, path, selected));
            }
            menu.ShowAsContext();
        }
        line.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
        EditorGUI.PropertyField(line, repetitions, new GUIContent("Repetitions"));
        EditorGUI.EndProperty();
    }

    private static void Assign(Object owner, string path, MonoBehaviour algorithm)
    {
        var serialized = new SerializedObject(owner);
        var property = serialized.FindProperty(path);
        if (property == null) return;
        property.objectReferenceValue = algorithm;
        serialized.ApplyModifiedProperties();
    }
}
