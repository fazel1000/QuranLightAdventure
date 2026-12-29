using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor only. The original shipyard owns all gameplay, interaction and distance switches.
internal static partial class TimberArkBuilder
{
    const string ConstructorMaterials = "Assets/WoodenConstructorUnity/Materials/";

    static (Mesh mesh, Material[] slots) ConstructorHull(string key)
    {
        using var input = File.OpenRead(Folder + "Editor/" + key + ".bytes");
        using var compressed = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new BinaryReader(compressed);
        int Count(int limit)
        {
            int value = reader.ReadInt32();
            if (value < 1 || value > limit) throw new InvalidDataException(key);
            return value;
        }

        int count = Count(8);
        var slots = new Material[count];
        var triangles = new int[count][];
        var vertices = new System.Collections.Generic.List<Vector3>();
        var normals = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        for (int part = 0; part < count; part++)
        {
            string material = Encoding.ASCII.GetString(reader.ReadBytes(Count(64)));
            slots[part] = Load<Material>(ConstructorMaterials + material + ".mat");
            int n = Count(65534);
            int size = Count(300000);
            int offset = vertices.Count;
            if (offset + n > 65534 || size % 3 != 0) throw new InvalidDataException(key);
            for (int i = 0; i < n; i++)
            {
                vertices.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                uv.Add(new Vector2(reader.ReadSingle(), reader.ReadSingle()));
                normals.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
            }
            var indices = triangles[part] = new int[size];
            for (int i = 0; i < size; i++)
            {
                int index = reader.ReadInt32();
                if ((uint)index >= (uint)n) throw new InvalidDataException(key);
                indices[i] = index + offset;
            }
        }
        var mesh = new Mesh { name = key };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        mesh.subMeshCount = count;
        for (int i = 0; i < count; i++) mesh.SetTriangles(triangles[i], i, false);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return (Bake(mesh, key + ".asset"), slots);
    }

    static void SetConstructorHull(Transform target, (Mesh mesh, Material[] slots) data)
    {
        if (!target || !target.TryGetComponent<MeshRenderer>(out var renderer) ||
            !target.TryGetComponent<MeshFilter>(out var filter))
            throw new InvalidOperationException("Shipyard needs its original Hull and Distant objects.");
        filter.sharedMesh = data.mesh;
        renderer.sharedMaterials = data.slots;
    }

    [MenuItem("Quran Kids/Noah/Build Wooden Constructor Ark", false, 1802)]
    static void ConstructorFromQuranKids() => BuildConstructorArk();

    [MenuItem("Tools/Journey/Noah/Build Wooden Constructor Ark")]
    static void BuildConstructorArk()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var sites = scene.GetRootGameObjects().SelectMany(x =>
            x.GetComponentsInChildren<JourneyArk>(true)).ToArray();
        var marker = Selection.activeTransform;
        bool separate = marker && marker.name == "ArkPoint" && marker.gameObject.scene == scene;
        var source = marker && !separate ? marker.GetComponentInParent<JourneyArk>(true) : null;
        if (!source || source.gameObject.scene != scene)
            source = sites.Length == 1 ? sites[0] : separate ?
                (sites.FirstOrDefault(x => x.timberCrew) ?? sites.FirstOrDefault()) : null;
        if (!source || source.people == null || source.people.Length != 11 ||
            !source.near || !source.far || !source.template || !source.actors)
        {
            EditorUtility.DisplayDialog("Wooden Constructor", sites.Length == 0 ?
                "Build the coastal shipyard V3 first via Tools > Journey > Noah, then select it." :
                "Select a complete V3 or half-built timber shipyard in the active scene.", "OK");
            return;
        }
        var position = separate ? marker.position : source.transform.position;
        var rotation = separate ? Quaternion.Euler(0, marker.eulerAngles.y, 0) : source.transform.rotation;
        if (separate && sites.Any(s => Vector3.Distance(s.transform.position, position) < 105))
        {
            EditorUtility.DisplayDialog("Wooden Constructor",
                "Move ArkPoint at least 105 metres away, or select the existing ark to upgrade it.", "OK");
            return;
        }
        if (!separate && !EditorUtility.DisplayDialog("Wooden Constructor",
            "Replace " + source.name + " here? Keeps its crew, interactions and progress ID. Undo is available.",
            "Replace", "Cancel")) return;

        GameObject copy = null;
        try
        {
            var portrait = Load<Texture2D>(Folder + "ConstructorPortrait.png");
            var closeHull = ConstructorHull("RibsNear");
            var distantHull = ConstructorHull("RibsFar");
            copy = Object.Instantiate(source.gameObject, position, rotation, source.transform.parent);
            copy.name = "Noah | Wooden Constructor Ark";
            var site = copy.GetComponent<JourneyArk>();
            if (separate) site.siteId = sites.Max(s => s.siteId) + 1;
            if (!site.timberCrew) Convert(site);
            SetConstructorHull(site.near.transform.Find("Hull"), closeHull);
            SetConstructorHull(site.far.transform, distantHull);
            site.portrait = portrait;
            site.near.SetActive(true);
            site.far.SetActive(false);
            site.actors.SetActive(true);
            copy.SetActive(true);
            EditorUtility.SetDirty(site);
            AssetDatabase.SaveAssets();
        }
        catch (Exception error)
        {
            if (copy) Object.DestroyImmediate(copy);
            Debug.LogException(error);
            EditorUtility.DisplayDialog("Could not build the ark", error.Message, "OK");
            return;
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Wooden Constructor Ark");
        Undo.RegisterCreatedObjectUndo(copy, "Build Wooden Constructor Ark");
        if (!separate) Undo.DestroyObjectImmediate(source.gameObject);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = copy;
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
