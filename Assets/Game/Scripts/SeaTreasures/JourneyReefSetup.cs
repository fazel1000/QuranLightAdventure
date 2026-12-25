#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class JourneyReefSetup
{
    [MenuItem("Quran Kids/Sea/Validate Reef")]
    static void Validate()
    {
        var shader=Resources.Load<Shader>("JourneyReefSkin");
        if(!shader || ShaderUtil.ShaderHasError(shader) || !shader.isSupported)
        { Debug.LogError("Check the JourneyReefSkin shader and active URP renderer."); return; }
        foreach(string id in new[]{"Depth","Prayer","Shore","Pearl"})
            if(!Resources.Load<Texture2D>("JourneyAyah"+id))Debug.LogError("Missing verse card: "+id);
        if(!Resources.Load<AudioClip>("JourneyWhaleSong"))Debug.LogError("Missing whale call.");
        for(int i=0;i<5;i++)
        {
            Mesh mesh=i<3?new JourneyReefMesh().Build(i):new JourneyReefMesh().Whale(i==4);
            try
            {
                if(mesh.vertexCount<250 || mesh.normals.Length!=mesh.vertexCount || mesh.colors.Length!=mesh.vertexCount)
                    throw new System.InvalidOperationException("Invalid reef mesh");
                foreach(var v in mesh.vertices)
                    if(!mesh.bounds.Contains(v)) throw new System.InvalidOperationException("Reef mesh bounds");
                foreach(int index in mesh.triangles)
                    if(index<0 || index>=mesh.vertexCount)throw new System.InvalidOperationException("Reef mesh index");
            }
            finally { Object.DestroyImmediate(mesh); }
        }
        int count=0;
        var ids=new System.Collections.Generic.HashSet<string>();
        foreach(var gem in Object.FindObjectsByType<JourneySeaTreasure>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if(gem.gameObject.scene!=SceneManager.GetActiveScene()) continue;
            count++;
            if(!gem.visual || !gem.isActiveAndEnabled || !gem.TryGetComponent<SphereCollider>(out var pick) || !pick.enabled)
                Debug.LogWarning("Check this treasure's visual, collider and enabled state.",gem);
            if(!string.IsNullOrEmpty(gem.CollectibleId) && !ids.Add(gem.CollectibleId))
                Debug.LogWarning("Duplicate treasure ID. This pair shares saved progress.",gem);
            bool wet=false;
            foreach(var w in Object.FindObjectsByType<JourneyWaterVolume>(FindObjectsSortMode.None))
                if(w.gameObject.scene==gem.gameObject.scene && w.ContainsWaterAt(gem.transform.position)) wet=true;
            if(!wet)Debug.LogWarning("Treasure center outside the water volume.",gem);
        }
        if(count==0)Debug.LogWarning("Run Setup First Grade Reef or place treasure prefabs.");
        Debug.Log($"Reef geometry and shader checked. Treasures in scene: {count}. Check Console warnings.");
    }

    [MenuItem("Quran Kids/Sea/Setup First Grade Reef")]
    static void Setup()
    {
        var scene=SceneManager.GetActiveScene();
        if(Application.isPlaying || scene.name!="First Grade of Elementary School")
        {
            Debug.LogWarning("Open First Grade of Elementary School outside Play Mode.");return;
        }
        JourneyWaterVolume sea=null;
        JourneyReef reef=null;
        int gems=0;
        foreach(var root in scene.GetRootGameObjects())
        {
            if(!sea)sea=root.GetComponentInChildren<JourneyWaterVolume>(true);
            if(!reef)reef=root.GetComponentInChildren<JourneyReef>(true);
            gems+=root.GetComponentsInChildren<JourneySeaTreasure>(true).Length;
        }
        if(!sea || !sea.IsUsable){Debug.LogError("A usable JourneyWaterVolume is required.");return;}
        if(!reef)
        {
            var g=new GameObject("Journey Reef");
            Undo.RegisterCreatedObjectUndo(g,"Create reef");
            reef=Undo.AddComponent<JourneyReef>(g);
        }
        Selection.activeObject=reef;
        if(gems>0){Debug.Log($"Kept all {gems} existing treasures. Save the scene.");return;}
        string[] names={"Pearl of Light","Ocean Star","Noor Crystal"};
        var prefabs=new GameObject[3];
        for(int i=0;i<3;i++)
        {
            prefabs[i]=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/SeaTreasures/"+names[i]+".prefab");
            if(!prefabs[i] || !prefabs[i].GetComponent<JourneySeaTreasure>())
            {Debug.LogError("Missing treasure prefab "+names[i]);return;}
        }
        Physics.SyncTransforms();
        var box=sea.Region;
        var rng=new System.Random(7296);
        var positions=new System.Collections.Generic.List<Vector3>();
        for(int i=0;i<600 && positions.Count<18;i++)
        {
            Vector3 p=box.transform.TransformPoint(box.center+new Vector3(
                ((float)rng.NextDouble()-.5f)*box.size.x*.94f,0,((float)rng.NextDouble()-.5f)*box.size.z*.94f));
            p.y=sea.SurfaceY-.15f;
            if(!Physics.Raycast(p,Vector3.down,out var hit,p.y-box.bounds.min.y,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            if(hit.normal.y<.66f || hit.distance<2f || hit.rigidbody) continue;
            p=hit.point+Vector3.up*.82f;
            if(!sea.ContainsWaterAt(p) || Physics.CheckSphere(p,.59f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            if(positions.Exists(other=>(other-p).sqrMagnitude<25f)) continue;
            int type=positions.Count%3;
            var g=(GameObject)PrefabUtility.InstantiatePrefab(prefabs[type],scene);
            Undo.RegisterCreatedObjectUndo(g,"Place sea treasure");
            g.transform.position=p;
            var gem=g.GetComponent<JourneySeaTreasure>();
            gem.SetEditorId(System.Guid.NewGuid().ToString("N"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(gem);
            PrefabUtility.RecordPrefabInstancePropertyModifications(g.transform);
            positions.Add(p);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log($"Placed {positions.Count} treasures. Inspect positions and save the scene.");
        if(positions.Count<3)Debug.LogWarning("Too few clear seabed positions. Place the missing prefabs manually.");
    }
}
#endif
