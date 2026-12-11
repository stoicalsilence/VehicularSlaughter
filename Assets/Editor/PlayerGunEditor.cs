using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerGun))]
public sealed class PlayerGunEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("startingWeaponProfile"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("weaponViewmodels"), true);
        bool usesProfile = serializedObject.FindProperty("startingWeaponProfile").objectReferenceValue != null;
        var excluded = new List<string> { "m_Script", "startingWeaponProfile", "weaponViewmodels" };
        if (usesProfile)
        {
            EditorGUILayout.HelpBox("The starting profile overrides weapon settings and PlayerStats weapon values once in Awake. Edit the profile asset for base stats, sounds and animation. Run upgrades still modify PlayerStats. Weapon Viewmodels connects each profile to its scene arms and attachment points.", MessageType.Info);
            foreach (var field in typeof(PlayerGunProfile).GetFields())
                if (serializedObject.FindProperty(field.Name) != null) excluded.Add(field.Name);
            excluded.AddRange(new[] { "weaponAnimator", "muzzlePoint", "muzzleFlash", "casingEjectPoint" });
        }
        DrawPropertiesExcluding(serializedObject, excluded.ToArray());
        serializedObject.ApplyModifiedProperties();
    }
}
