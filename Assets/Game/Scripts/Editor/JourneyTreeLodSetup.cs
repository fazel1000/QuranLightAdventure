using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class JourneyTreeLodSetup
{
    private const string Folder = "Assets/Game/JourneyTreeLODs";

    [MenuItem("Tools/Journey/Graphics/Register Selected Tree LODs")]
    private static void Register() => RegisterTrees(false);

    [MenuItem("Tools/Journey/Graphics/Prepare Birch and Spruce Terrain LODs")]
    private static void PrepareForest() => RegisterTrees(true);

    private static void RegisterTrees(bool fromTerrain)
    {
        var scene = SceneManager.GetActiveScene();
        JourneyGraphicsSettings settings = null;
        foreach (var root in scene.GetRootGameObjects())
        {
            settings = root.GetComponentInChildren<JourneyGraphicsSettings>(true);
            if (settings) break;
        }
        if (!settings || Application.isPlaying)
        {
            Debug.LogWarning("Open the gameplay scene outside Play Mode first.");
            return;
        }
        var sources = new HashSet<GameObject>();
        if (fromTerrain)
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if (!terrain.terrainData) continue;
                foreach (var prototype in terrain.terrainData.treePrototypes)
                {
                    var source = prototype.prefab;
                    var group = source ? source.GetComponent<LODGroup>() : null;
                    if (group && JourneyTreeQuality.IsLightTree(group.GetLODs()) &&
                        !AssetDatabase.GetAssetPath(source).StartsWith(Folder + "/"))
                        sources.Add(source);
                }
            }
            if (sources.Count == 0)
            {
                Debug.Log("No matching Birch or Spruce prototypes on this scene's Terrains.");
                return;
            }
        }
        else foreach (var selected in Selection.gameObjects)
        {
            string path = AssetDatabase.GetAssetPath(selected);
            if (string.IsNullOrEmpty(path))
                path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(selected);
            if (string.IsNullOrEmpty(path) || path.StartsWith(Folder + "/")) continue;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var group = source ? source.GetComponent<LODGroup>() : null;
            if (group && group.lodCount >= 2) sources.Add(source);
        }
        if (sources.Count == 0)
        {
            Debug.LogWarning("Select a tree prefab with an LODGroup on the root and at least two levels.");
            return;
        }
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game", "JourneyTreeLODs");
        var quality = settings.GetComponent<JourneyTreeQuality>();
        if (!quality) quality = Undo.AddComponent<JourneyTreeQuality>(settings.gameObject);
        Undo.RecordObject(quality, "Register tree LODs");
        foreach (var source in sources)
        {
            if (JourneyTreeQuality.IsLightTree(source.GetComponent<LODGroup>().GetLODs()))
            {
                string prefix = Folder + "/" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                var near = Bake(source, 0, prefix + "_ForestHigh.prefab", true);
                var far = Bake(source, 1, prefix + "_ForestMedium.prefab", true);
                var mapping = quality.trees.Find(t => t.original == source);
                if (mapping == null)
                {
                    mapping = new JourneyTreeQuality.Tree { original = source };
                    quality.trees.Add(mapping);
                }
                mapping.high = near;
                mapping.low = far;
                continue;
            }
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            bool reduced = JourneyTreeQuality.IsReducedForestTree(source.GetComponent<LODGroup>());
            var high = reduced ? source : Bake(source, 1, Folder + "/" + guid + "_High.prefab");
            var low = source.GetComponent<LODGroup>().lodCount > 2
                ? Bake(source, 2, Folder + "/" + guid + "_Low.prefab") : high;
            var tree = quality.trees.Find(t => t.original == source);
            if (tree == null) { tree = new JourneyTreeQuality.Tree(); quality.trees.Add(tree); }
            tree.original = source;
            tree.high = high;
            tree.low = low;
        }
        EditorUtility.SetDirty(quality);
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"Registered {sources.Count} tree prefab(s). Save the scene.");
    }

    private static GameObject Bake(GameObject source, int first, string path, bool forest = false)
    {
        var copy = UnityEngine.Object.Instantiate(source);
        try
        {
            copy.name = source.name;
            var group = copy.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            var reduced = new LOD[lods.Length - first];
            Array.Copy(lods, first, reduced, 0, reduced.Length);
            var keep = new HashSet<Renderer>();
            foreach (var lod in reduced) keep.UnionWith(lod.renderers);
            if (forest)
            {
                // Main camera 60 degrees, High bias 2, Medium bias 0.75.
                // Painted instance scales also scale these nominal distances.
                float factor = (first == 0 ? 2f : 0.75f) / (2f * Mathf.Tan(30f * Mathf.Deg2Rad));
                JourneyTreeQuality.ConfigureLightTree(group, lods, first != 0, factor);
            }
            else group.SetLODs(reduced);
            for (int i = 0; i < first; i++)
                foreach (var renderer in lods[i].renderers)
                {
                    if (!renderer || keep.Contains(renderer)) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    UnityEngine.Object.DestroyImmediate(renderer);
                    if (filter && !filter.GetComponent<Renderer>()) UnityEngine.Object.DestroyImmediate(filter);
                }
            var result = PrefabUtility.SaveAsPrefabAsset(copy, path);
            if (!result) throw new InvalidOperationException("Failed to create tree prefab: " + path);
            return result;
        }
        finally { UnityEngine.Object.DestroyImmediate(copy); }
    }
}
