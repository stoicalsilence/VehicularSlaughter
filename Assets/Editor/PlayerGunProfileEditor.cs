using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[CustomEditor(typeof(PlayerGunProfile))]
public sealed class PlayerGunProfileEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var profile = (PlayerGunProfile)target;
        if (profile.boltAction == null || !profile.boltAction.enabled) return;

        EditorGUILayout.HelpBox("Bolt action uses Fire, Cycle, Open, Insert Clip, Insert Round and Close as separate clips. States must match clip names, run at speed 1, and have no automatic transitions. Reload Anim is unused. Missing clips use timing placeholders while you animate.", MessageType.Info);
        var clips = new Dictionary<string, AnimationClip>
        {
            { "Idle", profile.idleAnim },
            { "Cycle", profile.boltAction.cycle }, { "Open", profile.boltAction.open },
            { "Insert Clip", profile.boltAction.insertClip },
            { "Insert Round", profile.boltAction.insertRound }, { "Close", profile.boltAction.close }
        };
        if (profile.shootAnim != null) clips.Add("Fire", profile.shootAnim);
        foreach (var clip in clips)
            if (clip.Value == null)
                EditorGUILayout.HelpBox(clip.Key + " clip is still unassigned.", MessageType.Warning);

        var controller = profile.animatorController as AnimatorController;
        if (controller == null || profile.animatorLayer < 0 || profile.animatorLayer >= controller.layers.Length)
        {
            EditorGUILayout.HelpBox("Assign an Animator Controller and valid layer to create the clip states.", MessageType.Warning);
            return;
        }
        if (!GUILayout.Button("Add missing clip states to controller")) return;
        var machine = controller.layers[profile.animatorLayer].stateMachine;
        Undo.RegisterCompleteObjectUndo(machine, "Add weapon animation states");
        foreach (var clip in clips.Values)
        {
            if (clip == null) continue;
            bool exists = false;
            foreach (var child in machine.states)
                if (child.state.name == clip.name) { exists = true; break; }
            if (exists) continue;
            var state = machine.AddState(clip.name);
            state.motion = clip;
            Undo.RegisterCreatedObjectUndo(state, "Add weapon animation state");
        }
        EditorUtility.SetDirty(controller);
    }
}
