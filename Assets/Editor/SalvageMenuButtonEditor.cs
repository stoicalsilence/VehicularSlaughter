using UnityEditor;
using UnityEditor.UI;

[CustomEditor(typeof(SalvageMenuButton)), CanEditMultipleObjects]
public sealed class SalvageMenuButtonEditor : ButtonEditor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("label"));
        serializedObject.ApplyModifiedProperties();
        base.OnInspectorGUI();
    }
}
