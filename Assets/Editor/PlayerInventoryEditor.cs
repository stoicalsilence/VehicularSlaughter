using System;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerInventory))]
public sealed class PlayerInventoryEditor : Editor
{
    private string search = string.Empty;
    private bool showGrantPanel = true;
    private Vector2 scrollPosition;
    private string resultMessage;

    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        PlayerInventory inventory = (PlayerInventory)target;
        if (Application.isPlaying && !EditorUtility.IsPersistent(inventory))
            DrawGrantPanel(inventory);
        else if (Application.isPlaying)
            EditorGUILayout.HelpBox("Select the Player Inventory in the running scene to grant items.", MessageType.Info);

        DrawDefaultInspector();
        serializedObject.Update();
        var pool = serializedObject.FindProperty("sharedItemPool").objectReferenceValue;
        var source = pool != null ? new SerializedObject(pool) : serializedObject;
        var items = source.FindProperty(pool != null ? "items" : "itemPool");
        using (new EditorGUI.DisabledScope(Application.isPlaying && pool != null))
        {
            EditorGUILayout.PropertyField(items, new GUIContent("Item Pool"), true);
            source.ApplyModifiedProperties();
        }
    }

    private void DrawGrantPanel(PlayerInventory inventory)
    {
        EditorGUILayout.Space();
        showGrantPanel = EditorGUILayout.Foldout(showGrantPanel, "Play Mode Item Grants", true);
        if (!showGrantPanel) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            search = EditorGUILayout.TextField("Search items", search);
            if (!string.IsNullOrEmpty(resultMessage))
                EditorGUILayout.HelpBox(resultMessage, MessageType.None);

            int matches = 0;
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.MaxHeight(340f));
            foreach (ItemDefinition item in inventory.ItemPool)
            {
                if (item == null || !MatchesSearch(item)) continue;
                matches++;
                DrawItemRow(inventory, item);
            }
            EditorGUILayout.EndScrollView();
            if (matches == 0)
                EditorGUILayout.LabelField("No matching items.", EditorStyles.miniLabel);
        }
        EditorGUILayout.Space();
    }

    private bool MatchesSearch(ItemDefinition item)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        return (item.displayName != null &&
                item.displayName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0) ||
               item.rarity.ToString().IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void DrawItemRow(PlayerInventory inventory, ItemDefinition item)
    {
        int current = inventory.GetStackCount(item);
        int cap = item.allowDuplicates ? item.maxStacks : 1;
        bool eligible = item.Unlocked && !inventory.IsBanished(item) && (cap == 0 || current < cap);

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(item.displayName, GUILayout.MinWidth(110f), GUILayout.ExpandWidth(true));
            GUILayout.Label(item.rarity.ToString(), EditorStyles.miniLabel, GUILayout.Width(68f));
            GUILayout.Label(current + "/" + (cap == 0 ? "∞" : cap.ToString()),
                EditorStyles.miniLabel, GUILayout.Width(45f));

            using (new EditorGUI.DisabledScope(!eligible))
            {
                if (GUILayout.Button("+1", GUILayout.Width(34f))) Grant(inventory, item, 1);
                if (GUILayout.Button("+5", GUILayout.Width(34f))) Grant(inventory, item, 5);
            }
            using (new EditorGUI.DisabledScope(!eligible || cap == 0))
                if (GUILayout.Button("Fill", GUILayout.Width(38f)))
                    Grant(inventory, item, cap - current);
        }
    }

    private void Grant(PlayerInventory inventory, ItemDefinition item, int count)
    {
        int granted = 0;
        for (int i = 0; i < count; i++)
        {
            if (!inventory.CollectItem(item)) break;
            granted++;
        }
        resultMessage = granted > 0
            ? "Granted " + granted + " × " + item.displayName + "."
            : "Could not grant " + item.displayName + ".";
        EditorApplication.QueuePlayerLoopUpdate();
        Repaint();
    }
}
