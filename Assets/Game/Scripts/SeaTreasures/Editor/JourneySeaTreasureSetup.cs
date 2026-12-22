#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Non-destructive authoring workflow: generate three reusable miniature 3D
// prefab assets, then place any number in the scene through the menu or Project.
[InitializeOnLoad]
public static class JourneySeaTreasureSetup
{
    private const string Root = "Assets/Game/SeaTreasures";
    private const string SceneName = "First Grade of Elementary School";
    private static readonly string[] Names = { "Pearl of Light", "Ocean Star", "Noor Crystal" };

    static JourneySeaTreasureSetup()
    {
        EditorSceneManager.sceneSaving += EnsureSceneIds;
        EditorApplication.playModeStateChanged += EnsurePlayModeIds;
    }

    [MenuItem("Quran Kids/Sea Treasures/Build 3 Prefabs")]
    private static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("Exit Play Mode before building Sea Treasures."); return; }
        EnsureFolder(Root);
        for (int i = 0; i < Names.Length; i++) GetPrefab(i);
        AssetDatabase.SaveAssets();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(0));
        Debug.Log("Sea Treasures: Three prefabs available in Assets/Game/SeaTreasures. Drag into the ocean, or use one of the Place commands.");
    }

    [MenuItem("Quran Kids/Sea Treasures/Place Pearl of Light")]
    private static void PlacePearl() => Place(0);
    [MenuItem("Quran Kids/Sea Treasures/Place Ocean Star")]
    private static void PlaceStar() => Place(1);
    [MenuItem("Quran Kids/Sea Treasures/Place Noor Crystal")]
    private static void PlaceCrystal() => Place(2);

    private static void Place(int kind)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.name != SceneName)
        { Debug.LogWarning("Open the First Grade of Elementary School scene first."); return; }
        EnsureFolder(Root);
        GameObject prefab = GetPrefab(kind);
        if (!prefab) return;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(instance, "Place Sea Treasure");
        instance.name = Names[kind];

        // Start at the scene view pivot; if the pivot is on dry ground, move
        // to the nearest configured sea volume, a few metres below the surface.
        Vector3 position = SceneView.lastActiveSceneView != null
            ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        Vector3 candidate = position;
        float nearest = float.PositiveInfinity;
        bool inside = false;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (var volume in root.GetComponentsInChildren<JourneyWaterVolume>(true))
            {
                if (!volume.IsUsable) continue;
                if (volume.ContainsWaterAt(position)) { inside = true; break; }
                var bounds = volume.Region.bounds;
                Vector3 p = bounds.ClosestPoint(new Vector3(position.x, volume.SurfaceY - 2f, position.z));
                // Clamp in the volume's own horizontal coordinate system.
                Vector3 local = volume.transform.InverseTransformPoint(p) - volume.Region.center;
                Vector3 half = volume.Region.size * .5f;
                local.x = Mathf.Clamp(local.x, -half.x * .96f, half.x * .96f);
                local.z = Mathf.Clamp(local.z, -half.z * .96f, half.z * .96f);
                p = volume.transform.TransformPoint(local + volume.Region.center);
                p.y = Mathf.Clamp(volume.SurfaceY - 2f, bounds.min.y + .2f, volume.SurfaceY - .1f);
                float distance = (p - position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; candidate = p; }
            }
        instance.transform.position = inside ? position : candidate;
        var treasure = instance.GetComponent<JourneySeaTreasure>();
        treasure.SetEditorId(Guid.NewGuid().ToString("N"));
        PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
        EditorUtility.SetDirty(treasure);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = instance;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log("Sea Treasure placed. Move it underwater with the Transform position; save the scene. The cyan gizmo is its strict 2 metre collection radius.", instance);
    }

    private static void EnsurePlayModeIds(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode) return;
        for (int i = 0; i < SceneManager.sceneCount; i++) EnsureIds(SceneManager.GetSceneAt(i));
    }

    // Dragging or duplicating a prefab is supported. Preserve previous IDs and
    // assign new IDs only to additional instances, never reset existing rewards.
    private static void EnsureSceneIds(Scene scene, string path) => EnsureIds(scene);
    private static void EnsureIds(Scene scene)
    {
        if (!scene.isLoaded || scene.name != SceneName) return;
        var used = new HashSet<string>();
        bool changed = false;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var treasure in root.GetComponentsInChildren<JourneySeaTreasure>(true))
            {
                if (!string.IsNullOrEmpty(treasure.CollectibleId) && used.Add(treasure.CollectibleId)) continue;
                string id = Guid.NewGuid().ToString("N");
                treasure.SetEditorId(id); used.Add(id);
                PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
                EditorUtility.SetDirty(treasure); changed = true;
            }
        if (changed) EditorSceneManager.MarkSceneDirty(scene);
    }

    // Intentionally explicit single-item reset, not a global wallet reset.
    [MenuItem("Quran Kids/Sea Treasures/Reset Selected Treasure (Editor Test)")]
    private static void ResetSelected()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var item = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<JourneySeaTreasure>() : null;
        if (!item || string.IsNullOrEmpty(item.CollectibleId)) return;
        PlayerPrefs.DeleteKey(JourneyPlayProgress.Key(item.gameObject.scene, "SeaTreasure." + item.CollectibleId));
        PlayerPrefs.Save();
        Debug.Log("Selected treasure claim reset for the next Play Mode test. Wallet was not changed.", item);
    }

    private static string PrefabPath(int kind) => Root + "/" + Names[kind] + ".prefab";
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\','/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    private static GameObject GetPrefab(int kind)
    {
        string path = PrefabPath(kind);
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing; // Don't overwrite designer edits.
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        if (!shader) { Debug.LogError("Sea Treasures: No URP/Lit or Standard shader available."); return null; }

        Material shell = Mat("Ocean shell", shader, new Color(.10f,.45f,.48f), .22f,.70f, new Color(.015f,.07f,.07f));
        Material shellInterior = Mat("Warm shell", shader, new Color(.95f,.61f,.38f), .19f,.60f, new Color(.07f,.025f,.012f));
        Material gold = Mat("Sun gold", shader, new Color(.95f,.62f,.14f), .52f,.63f, new Color(.21f,.09f,.012f));
        Material turquoise = Mat("Noor turquoise", shader, new Color(.10f,.76f,.83f), .25f,.76f, new Color(.13f,.8f,.9f) * .8f);
        Material pearl = Mat("Pearl glow", shader, new Color(.95f,.98f,.90f), .17f,.83f, new Color(.65f,.85f,.72f));
        Material stone = Mat("Blue sea stone", shader, new Color(.11f,.19f,.23f), .17f,.35f, new Color(.005f,.012f,.02f));

        var root = new GameObject(Names[kind]);
        root.layer = 2;  // Ignore Raycast layer: no interference with existing aiming/picking systems.
        var pick = root.AddComponent<SphereCollider>();
        pick.isTrigger = true; pick.radius = .58f; pick.center = Vector3.up * .13f;
        var visual = new GameObject("Treasure Visual").transform;
        visual.SetParent(root.transform, false);
        var component = root.AddComponent<JourneySeaTreasure>();
        component.visual = visual; component.sparkleMaterial = pearl;
        component.rotationPerSecond = kind == 0 ? 13f : 20f;

        // A shared ring and tiny lights give all three prizes a familiar visual
        // vocabulary, while their silhouettes remain individually recognizable.
        Mesh torus = MeshAsset("Halo", () => Torus(.40f, .017f));
        Model(visual, "Gold halo", torus, gold, new Vector3(0,.09f,0), Vector3.one, Quaternion.identity);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            Sphere(visual, "Halo jewel", turquoise, new Vector3(Mathf.Cos(a)*.40f,.09f,Mathf.Sin(a)*.40f), Vector3.one*.05f);
        }

        if (kind == 0)
        {
            Mesh fan = MeshAsset("Scallop", Scallop);
            var position = new Vector3(0,.065f,-.21f);
            Model(visual,"Lower natural shell",fan,shell,position,new Vector3(1,.80f,1),Quaternion.Euler(6,0,0));
            Model(visual,"Iridescent inner shell",fan,shellInterior,position+Vector3.up*.015f,new Vector3(.9f,.72f,.91f),Quaternion.Euler(4,0,0));
            Model(visual,"Raised shell",fan,shell,position,Vector3.one,Quaternion.Euler(-72,0,0));
            Model(visual,"Coral lining",fan,shellInterior,position+Vector3.forward*.010f,Vector3.one*.91f,Quaternion.Euler(-70,0,0));
            Sphere(visual,"Luminous pearl",pearl,new Vector3(0,.22f,.09f),Vector3.one*.28f);
            Model(visual,"Pearl setting",torus,gold,new Vector3(0,.155f,.09f),Vector3.one*.38f,Quaternion.identity);
        }
        else if (kind == 1)
        {
            Mesh star = MeshAsset("Five point jewel",Star);
            Model(visual,"Golden star",star,gold,new Vector3(0,.25f,0),Vector3.one,Quaternion.Euler(90,0,0));
            Model(visual,"Blue enamel star",star,turquoise,new Vector3(0,.25f,-.06f),new Vector3(.75f,.75f,.75f),Quaternion.Euler(90,0,0));
            Sphere(visual,"Center gem",pearl,new Vector3(0,.25f,-.10f),Vector3.one*.15f);
        }
        else
        {
            Mesh crystal = MeshAsset("Faceted crystal",Crystal);
            Cylinder(visual,"Stone base",stone,new Vector3(0,.07f,0),new Vector3(.47f,.055f,.47f));
            Cylinder(visual,"Gold collar",gold,new Vector3(0,.135f,0),new Vector3(.36f,.023f,.36f));
            Model(visual,"Heart of light",crystal,turquoise,new Vector3(0,.32f,0),new Vector3(.85f,1.05f,.85f),Quaternion.identity);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f;
                var r = Quaternion.Euler(0,a,0);
                Model(visual,"Companion crystal",crystal,i==1?pearl:turquoise,
                    r*new Vector3(.16f,.21f,0),new Vector3(.50f,.59f,.50f),r*Quaternion.Euler(0,0,-23));
            }
        }
        var prefab = PrefabUtility.SaveAsPrefabAsset(root,path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static Material Mat(string name, Shader shader, Color color, float metal, float smooth, Color emission)
    {
        string path = Root + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
        if (m.HasProperty("_Color")) m.SetColor("_Color",color);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic",metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness",smooth);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull",0);
        if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor",emission); }
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        AssetDatabase.CreateAsset(m,path); return m;
    }
    private static Mesh MeshAsset(string name, Func<Mesh> create)
    {
        string p = Root + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(p);
        if (mesh) return mesh;
        mesh = create(); mesh.name=name; AssetDatabase.CreateAsset(mesh,p); return mesh;
    }
    private static void Model(Transform parent,string name,Mesh mesh,Material mat,Vector3 p,Vector3 scale,Quaternion r)
    {
        var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(parent,false); g.transform.localPosition=p;g.transform.localScale=scale;g.transform.localRotation=r;
        g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    private static void Sphere(Transform parent,string name,Material mat,Vector3 p,Vector3 scale) =>
        Primitive(parent,name,PrimitiveType.Sphere,mat,p,scale);
    private static void Cylinder(Transform parent,string name,Material mat,Vector3 p,Vector3 scale) =>
        Primitive(parent,name,PrimitiveType.Cylinder,mat,p,scale);
    private static void Primitive(Transform parent,string name,PrimitiveType type,Material mat,Vector3 p,Vector3 scale)
    {
        var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent,false);
        g.transform.localPosition=p;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=mat;
        UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
    }
    private static Mesh Surface(List<Vector3> v,List<int> t)
    {
        var mesh=new Mesh();mesh.SetVertices(v);mesh.SetTriangles(t,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
    }
    private static Mesh Torus(float radius,float wire)
    {
        const int n=48,m=8;var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<n;i++)for(int j=0;j<m;j++)
        {
            float a=i*2*Mathf.PI/n,b=j*2*Mathf.PI/m;
            float r=radius+wire*Mathf.Cos(b);
            v.Add(new Vector3(Mathf.Cos(a)*r,wire*Mathf.Sin(b),Mathf.Sin(a)*r));
        }
        for(int i=0;i<n;i++)for(int j=0;j<m;j++)
        {
            int a=i*m+j,b=((i+1)%n)*m+j,c=((i+1)%n)*m+(j+1)%m,d=i*m+(j+1)%m;
            t.AddRange(new[]{a,c,b,a,d,c});
        }
        return Surface(v,t);
    }
    private static Mesh Scallop()
    {
        const int n=48,m=12;var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<=m;i++)for(int j=0;j<=n;j++)
        {
            float u=(float)i/m, a=Mathf.Lerp(-1.43f,1.43f,(float)j/n);
            float flute=.5f+.5f*Mathf.Cos(a*23f);
            float r=(.015f+.50f*u) * (1f+.055f*flute*u);
            float x=Mathf.Sin(a)*r*.88f,z=Mathf.Cos(a)*r;
            float y=.105f*Mathf.Sin(Mathf.PI*u*.87f)*(1f+.17f*flute);
            v.Add(new Vector3(x,y,z));
        }
        for(int i=0;i<m;i++)for(int j=0;j<n;j++)
        {
            int a=i*(n+1)+j,b=(i+1)*(n+1)+j,c=b+1,d=a+1;
            t.AddRange(new[]{a,b,c,a,c,d});
        }
        return Surface(v,t);
    }
    private static Mesh Star()
    {
        var v=new List<Vector3>();var t=new List<int>();
        // Five pointed raised gem with a bevel, in its local XZ plane.
        v.Add(new Vector3(0,.08f,0));v.Add(new Vector3(0,-.045f,0));
        for(int i=0;i<10;i++)
        {
            float a=i*Mathf.PI/5f,r=(i%2==0?.33f:.15f);
            v.Add(new Vector3(Mathf.Sin(a)*r,.015f,Mathf.Cos(a)*r));
        }
        for(int i=0;i<10;i++)
        {
            int a=2+i,b=2+(i+1)%10;t.AddRange(new[]{0,a,b,1,b,a});
        }
        return Surface(v,t);
    }
    private static Mesh Crystal()
    {
        // Flat facets: vertices are independent per face, producing clean facets
        // instead of the rounded shading of a subdivided sphere.
        var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<6;i++)
        {
            float a=i*Mathf.PI/3,b=(i+1)*Mathf.PI/3;
            Vector3 l0=new Vector3(Mathf.Cos(a)*.10f,-.17f,Mathf.Sin(a)*.10f);
            Vector3 l1=new Vector3(Mathf.Cos(b)*.10f,-.17f,Mathf.Sin(b)*.10f);
            Vector3 u0=l0+Vector3.up*.27f,u1=l1+Vector3.up*.27f;
            int k=v.Count;v.AddRange(new[]{l0,l1,u1,u0});t.AddRange(new[]{k,k+2,k+1,k,k+3,k+2});
            k=v.Count;v.AddRange(new[]{u0,u1,new Vector3(.018f,.29f,0)});t.AddRange(new[]{k,k+2,k+1});
            k=v.Count;v.AddRange(new[]{l0,l1,new Vector3(0,-.21f,0)});t.AddRange(new[]{k,k+1,k+2});
        }
        return Surface(v,t);
    }
}
#endif
