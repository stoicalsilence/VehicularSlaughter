using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(HordeManager))]
[CanEditMultipleObjects]
public sealed class HordeManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var run = (HordeManager)target;
        EditorGUILayout.LabelField("Start final boss now (Play Mode)", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!Application.isPlaying || targets.Length != 1 ||
            !run.IsRunning || run.BossEncounterStarted || Time.timeScale <= 0))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Random")) run.DebugStartBoss(null);
            if (GUILayout.Button("HELO")) run.DebugStartBoss(typeof(HeloBoss));
            if (GUILayout.Button("LOCO")) run.DebugStartBoss(typeof(LocoBoss));
            if (GUILayout.Button("WORM")) run.DebugStartBoss(typeof(WormBoss));
        }
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }
}
