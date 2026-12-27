using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class JourneyTreeQuality : MonoBehaviour
{
    [Serializable]
    public class Tree
    {
        public GameObject original, high, low;
    }

    public List<Tree> trees = new List<Tree>();
    private readonly Dictionary<LODGroup, LOD[]> groups = new Dictionary<LODGroup, LOD[]>();
    private readonly Dictionary<Renderer, bool> enabledAtStart = new Dictionary<Renderer, bool>();
    private readonly Dictionary<TerrainData, TreePrototype[]> terrains = new Dictionary<TerrainData, TreePrototype[]>();
    private bool initialized;

    private static Mesh MeshOf(Renderer renderer)
    {
        if (!renderer) return null;
        var filter = renderer.GetComponent<MeshFilter>();
        return filter ? filter.sharedMesh : null;
    }

    public static bool IsReducedForestTree(LODGroup group)
    {
        if (!group || group.lodCount != 2) return false;
        foreach (var renderer in group.GetLODs()[0].renderers)
            if (renderer && (renderer.name == "tree_1_LOD2" || renderer.name == "tree_2_LOD2"))
                return true;
        return false;
    }

    private void Initialize()
    {
        var meshes = new HashSet<Mesh>();
        foreach (var tree in trees)
        {
            if (!tree.original || !tree.high || !tree.low) continue;
            var group = tree.original.GetComponent<LODGroup>();
            if (!group || group.lodCount < 2 || IsReducedForestTree(group)) continue;
            foreach (var renderer in group.GetLODs()[0].renderers)
                if (MeshOf(renderer)) meshes.Add(MeshOf(renderer));
        }
        foreach (var group in FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (group.gameObject.scene != gameObject.scene || group.lodCount < 2) continue;
            // These prefabs already contain just the original LOD2 and its billboard.
            // Dropping another level would leave a billboard even at close range.
            if (IsReducedForestTree(group)) continue;
            var lods = group.GetLODs();
            // An empty renderer override can leave a mesh drawing outside the LODGroup.
            // Recover only a unique matching child, keeping the scene asset unchanged.
            if (lods.Length == 2 && lods[0].renderers.Length == 1 && !lods[0].renderers[0] &&
                lods[1].renderers.Length == 1 && lods[1].renderers[0])
            {
                var card = lods[1].renderers[0];
                int suffix = card.name.IndexOf("_billboard", StringComparison.OrdinalIgnoreCase);
                if (suffix > 0)
                {
                    string stem = card.name.Substring(0, suffix);
                    var candidates = Array.FindAll(group.GetComponentsInChildren<MeshRenderer>(true),
                        r => r != card && r.name.Equals(stem, StringComparison.OrdinalIgnoreCase));
                    if (candidates.Length == 1)
                    {
                        lods[0].renderers[0] = candidates[0];
                        if (IsLightTree(lods)) repaired.Add(group);
                        else lods[0].renderers[0] = null;
                    }
                }
            }
            if (IsLightTree(lods))
            {
                lightSizes.Add(group, group.size);
                lightFades.Add(group, group.fadeMode);
            }
            else if (!Array.Exists(lods[0].renderers, r => meshes.Contains(MeshOf(r)))) continue;
            groups.Add(group, lods);
            foreach (var lod in lods)
                foreach (var r in lod.renderers)
                    if (r) enabledAtStart[r] = r.enabled;
        }
        foreach (var terrain in FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var data = terrain.terrainData;
            if (terrain.gameObject.scene != gameObject.scene || !data || terrains.ContainsKey(data)) continue;
            var prototypes = data.treePrototypes;
            if (Array.Exists(prototypes, p => trees.Exists(t => t.original == p.prefab && t.high && t.low)))
                terrains.Add(data, prototypes);
        }
        initialized = true;
    }

    // FFE Birch and Spruce have one mesh and one shader billboard.
    // Identify the billboard even on renamed or extracted instances.
    public static bool IsLightTree(LOD[] levels)
    {
        if (levels.Length != 2 || levels[0].renderers.Length != 1 ||
            levels[1].renderers.Length != 1) return false;
        var mesh = levels[0].renderers[0];
        var card = levels[1].renderers[0];
        if (!mesh || !card || mesh == card) return false;
        string name = card.name;
        return (name.StartsWith("Birch_", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Spruce_", StringComparison.OrdinalIgnoreCase)) &&
               name.IndexOf("_billboard", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private readonly Dictionary<LODGroup, float> lightSizes = new Dictionary<LODGroup, float>();
    private float projection;
    private readonly HashSet<LODGroup> repaired = new HashSet<LODGroup>();
    private bool mediumTrees;

    // Unity compares projected size against each screen-height threshold.
    // Normalizing size also handles tall trees where the threshold would exceed 1.
    private static float Projection(Camera camera)
    {
        float fov = camera && !camera.orthographic ? camera.fieldOfView : 60f;
        return QualitySettings.lodBias / (2f * Mathf.Tan(Mathf.Clamp(fov, 1f, 179f) * Mathf.Deg2Rad * 0.5f));
    }

    private static void SetTreeSize(LODGroup group, float factor)
    {
        Vector3 scale = group.transform.lossyScale;
        float largest = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        group.size = 5f / (factor * Mathf.Max(0.0001f, largest));
    }

    public static void ConfigureLightTree(LODGroup group, LOD[] levels, bool medium, float factor)
    {
        // SetTreeSize makes projected height 5 / distance in world metres.
        var last = levels[levels.Length - 1];
        last.screenRelativeTransitionHeight = 5f / (medium ? 85f : 140f);
        group.fadeMode = LODFadeMode.None;
        if (medium)
        {
            group.SetLODs(new[] { last });
        }
        else
        {
            var first = levels[0];
            first.screenRelativeTransitionHeight = 0.5f;
            group.SetLODs(new[] { first, last });
        }
        SetTreeSize(group, factor);
    }

    private void LateUpdate()
    {
        if (mediumTrees || lightSizes.Count == 0) return;
        float next = Projection(Camera.main);
        // Keep Unity's native per-camera LOD selection. Only update sizing on zoom.
        if (Mathf.Abs(next - projection) < 0.03f * projection) return;
        projection = next;
        foreach (var pair in lightSizes)
            if (pair.Key) SetTreeSize(pair.Key, projection);
    }

    public void Apply(bool low)
    {
        if (!initialized) Initialize();
        mediumTrees = low;
        projection = Projection(Camera.main);
        foreach (var entry in groups)
        {
            if (!entry.Key) continue;
            var original = entry.Value;
            if (lightSizes.ContainsKey(entry.Key))
            {
                ConfigureLightTree(entry.Key, original, low, projection);
                var mesh = original[0].renderers[0];
                if (mesh) mesh.enabled = !low && enabledAtStart[mesh];
                continue;
            }
            int first = Mathf.Min(low ? 2 : 1, original.Length - 1);
            var remaining = new LOD[original.Length - first];
            Array.Copy(original, first, remaining, 0, remaining.Length);
            var visible = new HashSet<Renderer>();
            foreach (var lod in remaining) visible.UnionWith(lod.renderers);
            entry.Key.SetLODs(remaining);
            foreach (var lod in original)
                foreach (var r in lod.renderers)
                    if (r) r.enabled = enabledAtStart[r] && visible.Contains(r);
        }
        foreach (var entry in terrains)
        {
            if (!entry.Key) continue;
            var prototypes = entry.Key.treePrototypes;
            for (int i = 0; i < prototypes.Length && i < entry.Value.Length; i++)
            {
                var tree = trees.Find(t => t.original == entry.Value[i].prefab && t.high && t.low);
                if (tree != null) prototypes[i].prefab = low ? tree.low : tree.high;
            }
            entry.Key.treePrototypes = prototypes;
            entry.Key.RefreshPrototypes();
        }
    }

    private readonly Dictionary<LODGroup, LODFadeMode> lightFades = new Dictionary<LODGroup, LODFadeMode>();

    private void OnDestroy()
    {
        foreach (var entry in terrains)
            if (entry.Key) { entry.Key.treePrototypes = entry.Value; entry.Key.RefreshPrototypes(); }
        foreach (var entry in groups)
            if (entry.Key)
            {
                if (repaired.Contains(entry.Key)) entry.Value[0].renderers[0] = null;
                entry.Key.SetLODs(entry.Value);
            }
        foreach (var pair in lightSizes)
            if (pair.Key)
            {
                pair.Key.size = pair.Value;
                pair.Key.fadeMode = lightFades[pair.Key];
            }
        foreach (var entry in enabledAtStart)
            if (entry.Key) entry.Key.enabled = entry.Value;
    }
}
