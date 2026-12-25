using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[FilePath("ProjectSettings/JourneyTerrainBuildSettings.asset", FilePathAttribute.Location.ProjectFolder)]
internal sealed class JourneyTerrainBuildSettings : ScriptableSingleton<JourneyTerrainBuildSettings>
{
    [SerializeField] private string mainTerrainGuid;

    [Serializable]
    private sealed class TextureSizeException
    {
        public Texture texture;
        [Min(1024)] public int maxSize = 2048;
    }

    // Existing selected TerrainData is kept in the same project setting.
    // These optional fields let deliberately high-resolution textures stay
    // exempt without treating every newly imported 2048/4096 default as one.
    [SerializeField] private bool preserveHigherPlatformOverrides = true;
    [SerializeField] private List<TextureSizeException> textureSizeExceptions = new List<TextureSizeException>();
    internal bool PreserveHigherPlatformOverrides => preserveHigherPlatformOverrides;

    internal void AddTextureSizeExceptions(Dictionary<string, int> limits)
    {
        if (textureSizeExceptions == null) return;
        foreach (var item in textureSizeExceptions)
        {
            if (item == null || !item.texture) continue;
            string path = AssetDatabase.GetAssetPath(item.texture);
            if (string.IsNullOrEmpty(path)) continue;
            int maxSize = Mathf.Clamp(Mathf.ClosestPowerOfTwo(item.maxSize), 1024, 16384);
            limits[path] = maxSize;
        }
    }

    internal string ResolveGuid(string fallback)
    {
        return string.IsNullOrEmpty(mainTerrainGuid) ? fallback : mainTerrainGuid;
    }

    [SettingsProvider]
    private static SettingsProvider CreateProvider()
    {
        return new SettingsProvider("Project/Journey/Graphics", SettingsScope.Project)
        {
            label = "Graphics",
            guiHandler = _ => instance.DrawSettings()
        };
    }

    private void DrawSettings()
    {
        string path = string.IsNullOrEmpty(mainTerrainGuid) ? null : AssetDatabase.GUIDToAssetPath(mainTerrainGuid);
        var current = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        EditorGUI.BeginChangeCheck();
        var selected = (TerrainData)EditorGUILayout.ObjectField("Main Terrain Data", current, typeof(TerrainData), false);
        if (EditorGUI.EndChangeCheck())
        {
            mainTerrainGuid = selected ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(selected)) : "";
            Save(true);
        }
        if (!string.IsNullOrEmpty(mainTerrainGuid) && !selected)
            EditorGUILayout.HelpBox("The selected TerrainData is missing. Assign the local TerrainData used by Terrain - Journey - Main.", MessageType.Warning);
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("General build texture limit: 1024. Diffuse textures of the selected Main Terrain: 2048. " +
            "Other explicitly selected size exceptions retain their setting. Unused surface maps are still stripped.", MessageType.Info);
        var settings = new SerializedObject(this);
        settings.Update();
        EditorGUILayout.PropertyField(settings.FindProperty("preserveHigherPlatformOverrides"),
            new GUIContent("Keep custom platform size overrides", "Keep a target-platform maximum above 1024 when it is different from the default import maximum."));
        EditorGUILayout.PropertyField(settings.FindProperty("textureSizeExceptions"),
            new GUIContent("Additional texture size exceptions"), true);
        if (settings.ApplyModifiedProperties()) Save(true);
    }
}
