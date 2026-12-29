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
internal static class DawnArkBuilder
{
    const string ConstructorMaterials = "Assets/WoodenConstructorUnity/Materials/";

    const string Folder="Assets/Game/Noah/";
    static T Load<T>(string path) where T:Object
    {
        var obj=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!obj) throw new FileNotFoundException(path);
        return obj;
    }
    static T Bake<T>(T value,string file) where T:Object
    {
        var asset=AssetDatabase.LoadAssetAtPath<T>(Folder+file);
        if(!asset)
        {
            AssetDatabase.CreateAsset(value,Folder+file);
            if(!AssetDatabase.Contains(value))throw new IOException(file);
            return value;
        }
        EditorUtility.CopySerialized(value,asset);
        EditorUtility.SetDirty(asset);
        Object.DestroyImmediate(value);
        return asset;
    }
    static Material Finish(string key, string source,Color tint)
    {
        string file="Dawn_"+key+".mat";
        Material mat;
        if(source.Length==0)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader) throw new InvalidOperationException("URP Lit missing.");
            mat=new Material(shader);
            mat.SetFloat("_Metallic",key=="Gold"?.37f:0);
        }
        else mat=new Material(Load<Material>(ConstructorMaterials+source+".mat"));
        mat.name="Dawn_"+key;
        mat.SetColor("_BaseColor",tint.gamma);
        mat.SetFloat("_Smoothness",key=="Gold"?.41f:.28f);
        mat.enableInstancing=true;
        return Bake(mat,file);
    }
    static void Crew(JourneyArk site)
    {
        // Rebind V3 or Timber crews to nine procedural work stations, leaving the guide in slot 10.
        if(!site.timberCrew)
        {
            foreach(var board in site.lumber) if(board) Object.DestroyImmediate(board.gameObject);
            site.lumber=Array.Empty<Transform>();
            Object.DestroyImmediate(site.people[9].root.gameObject);
            var reserved=new GameObject("Reserved index").transform;
            reserved.SetParent(site.actors.transform,false);
            reserved.localPosition=Vector3.down*1000;
            reserved.gameObject.SetActive(false);
            site.people[9]=new JourneyArk.Actor{root=reserved};
            site.timberCrew=site.gameObject.AddComponent<TimberCrew>();
        }
        if(site.timberCrew.cast!=null)
            foreach(var item in site.timberCrew.cast)
                if(item!=null && item.animator) item.animator.enabled=false;
        site.timberCrew.cast=Array.Empty<TimberCrew.Performance>();
        site.dawnYard=true;
        float[] x={-7,7,-21,21,-27,-6,27,13.6f,-16};
        for(int i=0;i<x.Length;i++)
        {
            var a=site.people[i];
            bool upper=i==5 || i==7;
            float z=upper?-14.7f:i==8?-25:-20.6f;
            a.root.localPosition=new Vector3(x[i],upper?6.4f:0,z+.54f*a.ratio);
            a.root.localRotation=Quaternion.Euler(0,180,0);
            a.root.gameObject.SetActive(true);
            a.tool.gameObject.SetActive(true);
        }
        foreach(var c in site.GetComponents<BoxCollider>())
            if((Mathf.Abs(c.center.z+24.5f)<.02f && Mathf.Abs(c.size.x-3.36f)<.03f) ||
                (Mathf.Abs(c.center.z+20.6f)<.02f && Mathf.Abs(Mathf.Abs(c.center.x)-27)<.01f) ||
                (Mathf.Abs(c.center.z+25)<.02f && Mathf.Abs(c.center.x+16)<.01f) ||
                (Mathf.Abs(c.center.z+15.92f)<.02f && Mathf.Abs(Mathf.Abs(c.center.x)-33)<.01f))
                Object.DestroyImmediate(c);
        foreach(float center in new[]{-27f,27f,-16f,-33f,33f})
        {
            var b=site.gameObject.AddComponent<BoxCollider>();
            bool logs=Mathf.Abs(center)==33;
            b.size=logs?new Vector3(6.8f,1.9f,3):new Vector3(3.2f,1.57f,1.04f);
            b.center=new Vector3(center,b.size.y*.5f,logs?-15.92f:center==-16?-25:-20.6f);
        }
        site.Pose(0,0,0);
    }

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

        int count = Count(14);
        var slots = new Material[count];
        var triangles = new int[count][];
        var vertices = new System.Collections.Generic.List<Vector3>();
        var normals = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        for (int part = 0; part < count; part++)
        {
            string material = Encoding.ASCII.GetString(reader.ReadBytes(Count(64)));
            slots[part] = Load<Material>(Folder + "Dawn_" + material + ".mat");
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

    [MenuItem("Quran Kids/Noah/Build Dawn Ark V5", false, 1805)]
    static void ConstructorFromQuranKids() => BuildConstructorArk();

    [MenuItem("Tools/Journey/Noah/Build Dawn Ark V5")]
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
            EditorUtility.DisplayDialog("Dawn Ark", sites.Length == 0 ?
                "Build the coastal shipyard V3 first via Tools > Journey > Noah, then select it." :
                "Select a complete V3 or half-built timber shipyard in the active scene.", "OK");
            return;
        }
        var position = separate ? marker.position : source.transform.position;
        var rotation = separate ? Quaternion.Euler(0, marker.eulerAngles.y, 0) : source.transform.rotation;
        if (separate && sites.Any(s => Vector3.Distance(s.transform.position, position) < 105))
        {
            EditorUtility.DisplayDialog("Dawn Ark",
                "Move ArkPoint at least 105 metres away, or select the existing ark to upgrade it.", "OK");
            return;
        }
        if (!separate && !EditorUtility.DisplayDialog("Dawn Ark",
            "Replace " + source.name + " here? Keeps its crew, interactions and progress ID. Undo is available.",
            "Replace", "Cancel")) return;

        GameObject copy = null;
        try
        {
            var portrait = Load<Texture2D>(Folder + "DawnPortrait.png");
            Finish("Honey","Wood_M",new Color(2.8f,1.55f,0.76f));
            Finish("Amber","Wood_M",new Color(1.9f,0.75f,0.32f));
            Finish("Walnut","WoodOld_M",new Color(0.77f,0.43f,0.33f));
            Finish("Cedar","Wood_M",new Color(1.18f,0.48f,0.26f));
            Finish("Sea","Wood_M",new Color(0.105f,1.33f,1.64f));
            Finish("Gold","",new Color(0.89f,0.44f,0.081f));
            Finish("Rope","RopeDetails_M",new Color(2f,1.55f,1.04f));
            Finish("Cloth","",new Color(0.022f,0.245f,0.29f));
            Finish("Linen","",new Color(0.98f,0.73f,0.39f));
            Finish("Iron","BaseMaterial",new Color(1.15f,0.96f,0.8f));
            var yard=ConstructorHull("DawnYard");
            var closeHull = ConstructorHull("DawnHull");
            var distantHull = ConstructorHull("DawnDistance");
            copy = Object.Instantiate(source.gameObject, position, rotation, source.transform.parent);
            copy.name = "Noah | Dawn Ark V5";
            var site = copy.GetComponent<JourneyArk>();
            if (separate) site.siteId = sites.Max(s => s.siteId) + 1;
            Crew(site);
            SetConstructorHull(site.near.transform.Find("Works"), yard);
            var obsolete=site.near.transform.Find("Yard");
            if(obsolete)
            {
                var retiredFilter=obsolete.GetComponent<MeshFilter>();
                var retiredRenderer=obsolete.GetComponent<MeshRenderer>();
                if(retiredFilter) retiredFilter.sharedMesh=null;
                if(retiredRenderer) retiredRenderer.sharedMaterials=Array.Empty<Material>();
                obsolete.gameObject.SetActive(false);
            }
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
        Undo.SetCurrentGroupName("Build Dawn Ark V5");
        Undo.RegisterCreatedObjectUndo(copy, "Build Dawn Ark V5");
        if (!separate) Undo.DestroyObjectImmediate(source.gameObject);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = copy;
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
