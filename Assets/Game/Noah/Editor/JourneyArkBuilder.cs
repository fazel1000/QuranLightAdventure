using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class JourneyArkBuilder
{
    const string Dir = "Assets/Game/Noah/Baked/";
    const string Source = "Assets/Game/Noah/Editor/Shipyard.bytes";
    static readonly Dictionary<string,Mesh> meshes = new Dictionary<string,Mesh>();
    static readonly Vector3[] stations = new Vector3[8];
    static readonly Vector3[] joints = {
        Vector3.zero,new Vector3(0,.91f,0),new Vector3(0,1.49f,0),
        new Vector3(-.3f,1.39f,0),new Vector3(-.32f,1.07f,0),
        new Vector3(.3f,1.39f,0),new Vector3(.32f,1.07f,0),
        new Vector3(-.131f,.87f,0),new Vector3(-.136f,.483f,0),
        new Vector3(.131f,.87f,0),new Vector3(.136f,.483f,0)
    };
    static readonly int[] parent = {-1,0,1,1,3,1,5,0,7,0,9};
    static readonly string[] jointNames = {"Root","Chest","Head","Shoulder L","Elbow L","Shoulder R","Elbow R","Hip L","Knee L","Hip R","Knee R"};
    static Material paint, light;

    static T Store<T>(T item,string name) where T : Object
    {
        string path=Dir+name;
        var existing=AssetDatabase.LoadAssetAtPath<T>(path);
        if (!existing) { AssetDatabase.CreateAsset(item,path); return item; }
        EditorUtility.CopySerialized(item,existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(item);
        return existing;
    }

    static void Bake()
    {
        if(!AssetDatabase.IsValidFolder(Dir.TrimEnd('/'))) AssetDatabase.CreateFolder("Assets/Game/Noah","Baked");
        var lit=Shader.Find("Universal Render Pipeline/Simple Lit");
        if(!lit) lit=Shader.Find("Universal Render Pipeline/Lit");
        var flat=Shader.Find("Universal Render Pipeline/Unlit");
        if(!lit || !flat) throw new InvalidOperationException("Enable URP before building the shipyard.");
        meshes.Clear();
        using (var file=File.OpenRead(Source))
        using (var zip=new GZipStream(file,CompressionMode.Decompress))
        using (var reader=new BinaryReader(zip))
        {
            string path=Dir+"Shipyard_BaseColor.png";
            File.WriteAllBytes(path,reader.ReadBytes(reader.ReadInt32()));
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var imp=(TextureImporter)AssetImporter.GetAtPath(path);
            imp.mipmapEnabled=true; imp.maxTextureSize=512; imp.wrapMode=TextureWrapMode.Clamp;
            imp.sRGBTexture=true; imp.isReadable=false;
            imp.textureCompression=TextureImporterCompression.Compressed;
            imp.SaveAndReimport();
            var atlas=new Material(lit){name="Ark Base Color",enableInstancing=true};
            atlas.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            atlas.SetColor("_BaseColor",Color.white);
            if(atlas.HasProperty("_Smoothness"))atlas.SetFloat("_Smoothness",0);
            if(atlas.HasProperty("_SpecColor"))atlas.SetColor("_SpecColor",Color.black);
            paint=Store(atlas,"Ark.mat");
            var face=new Material(flat){name="Warm Ivory"};
            face.SetColor("_BaseColor",new Color(1,.97f,.84f,1));
            light=Store(face,"Ivory.mat");
            int count=reader.ReadInt32();
            for(int k=0;k<count;k++)
            {
                string name=Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadInt32()));
                var points=new Vector3[reader.ReadInt32()];
                var tris=new int[reader.ReadInt32()];
                var uv=new Vector2[points.Length];
                bool person=name.StartsWith("Man",StringComparison.Ordinal);
                var weights=person?new BoneWeight[points.Length]:null;
                for(int i=0;i<points.Length;i++)
                {
                    points[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    int b=reader.ReadByte();
                    if(person)weights[i]=new BoneWeight{boneIndex0=b,weight0=1};
                }
                for(int i=0;i<tris.Length;i++)tris[i]=reader.ReadInt32();
                var mesh=new Mesh{name=name,vertices=points,uv=uv,triangles=tris};
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                if(person)
                {
                    var bind=new Matrix4x4[joints.Length];
                    for(int i=0;i<bind.Length;i++)bind[i]=Matrix4x4.Translate(-joints[i]);
                    mesh.bindposes=bind;mesh.boneWeights=weights;
                }
                meshes[name]=Store(mesh,name+".asset");
            }
            for(int i=0;i<8;i++)
            {
                stations[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                reader.ReadSingle();
            }
        }
        AssetDatabase.SaveAssets();
    }

    static Transform Child(Transform host,string name,Vector3 pos)
    {
        var tr=new GameObject(name).transform;
        tr.SetParent(host,false);tr.localPosition=pos;return tr;
    }
    static void Configure(Renderer r, bool casts)
    {
        r.shadowCastingMode=casts?ShadowCastingMode.On:ShadowCastingMode.Off;
        r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
    }
    static Transform Surface(Transform host,string name,Vector3 p=default)
    {
        var tr=Child(host,name,p);
        tr.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[name];
        var r=tr.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial=name=="Light"?light:paint;
        Configure(r,name=="Hull");
        return tr;
    }
    static JourneyArk.Actor Character(Transform actors,int index)
    {
        var root=Child(actors,index==7?"Noah - peace be upon him":"Builder "+(index+1),stations[index]);
        var rig=new Transform[joints.Length];
        for(int j=0;j<rig.Length;j++)
        {
            int p=parent[j];rig[j]=Child(p<0?root:rig[p],jointNames[j],joints[j]-(p<0?Vector3.zero:joints[p]));
        }
        var r=root.gameObject.AddComponent<SkinnedMeshRenderer>();
        r.sharedMesh=meshes["Man"+index];r.sharedMaterial=paint;r.bones=rig;r.rootBone=rig[0];
        r.localBounds=new Bounds(Vector3.up*1.06f,new Vector3(2.7f,2.95f,2.9f));
        r.quality=SkinQuality.Bone1;r.updateWhenOffscreen=false;Configure(r,false);
        if(index==7) Surface(rig[2],"Light",-joints[2]);
        return new JourneyArk.Actor{root=root,joints=rig,body=r};
    }
    static void Barrier(Transform root,float x,float y,float z,float w,float h,float d)
    {
        var box=root.gameObject.AddComponent<BoxCollider>();
        box.center=new Vector3(x,y,z);box.size=new Vector3(w,h,d);
    }
    static bool Spot(out Vector3 p,out Quaternion rotation)
    {
        p=Vector3.zero;rotation=Quaternion.identity;
        Transform anchor=Selection.activeTransform;
        if(anchor && anchor.gameObject.scene.IsValid() && anchor.name=="ArkPoint")
        {p=anchor.position;rotation=Quaternion.Euler(0,anchor.eulerAngles.y,0);return true;}
        var view=SceneView.lastActiveSceneView;
        if(!view || !view.camera)return false;
        var ray=view.camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
        float best=float.MaxValue;
        foreach(var t in Terrain.activeTerrains)
        {
            var c=t.GetComponent<TerrainCollider>();
            if(c && c.Raycast(ray,out RaycastHit hit,best))
            {p=hit.point;best=hit.distance;}
        }
        if(best==float.MaxValue)return false;
        Vector3 dir=Vector3.ProjectOnPlane(view.camera.transform.forward,Vector3.up);
        if(dir.sqrMagnitude>.01f) rotation=Quaternion.LookRotation(dir);
        return true;
    }

    [MenuItem("Tools/Journey/Noah/Build shipyard at beach")]
    static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var scene=SceneManager.GetActiveScene();
        Button low=null;
        foreach(var root in scene.GetRootGameObjects())
        {
            var old=root.GetComponentInChildren<JourneyArk>(true);
            if(old){Selection.activeGameObject=old.gameObject;Debug.Log("Shipyard already exists. Move the selected root or remove it before rebuilding.");return;}
            foreach(var b in root.GetComponentsInChildren<Button>(true))
                if(b.name=="Low Quality")low=b;
        }
        if(!low || !low.GetComponentInChildren<TMPro.TMP_Text>(true))
        {Debug.LogError("Open First Grade of Elementary School with the Low Quality button first.");return;}
        if(!Spot(out var point,out var yaw))
        {EditorUtility.DisplayDialog("Noah","Aim the Scene view at a flat beach or select an empty named ArkPoint at sand level.","OK");return;}
        // Only sample placement. Never modify TerrainData or flatten the beach.
        var terrain=Terrain.activeTerrains;
        float error=0;
        int measured=0;
        for(int k=-4;k<=4;k++)
        for(int j=-5;j<=-2;j++)
        {
            Vector3 sample=point+yaw*new Vector3(k*4.5f,0,j*4);
            foreach(var ground in terrain)
            {
                if(!ground || !ground.terrainData)continue;
                Vector3 local=sample-ground.transform.position;
                var size=ground.terrainData.size;
                if(local.x<0 || local.z<0 || local.x>size.x || local.z>size.z)continue;
                error=Mathf.Max(error,Mathf.Abs(ground.SampleHeight(sample)+ground.transform.position.y-point.y));
                measured++;break;
            }
        }
        if((measured<36 || error>.38f) && !EditorUtility.DisplayDialog("Check workshop ground",
            "The work area may be uneven or outside the terrain. Check the gold rectangle before saving. No terrain changes will be made.",
            "Place anyway","Cancel"))return;
        Bake();
        var go=new GameObject("Noah | Shipyard");
        try
        {
            go.transform.SetPositionAndRotation(point,yaw);
            var a=go.AddComponent<JourneyArk>();a.template=low;
            var close=Child(go.transform,"Working shipyard",Vector3.zero);
            a.near=close.gameObject;
            a.far=Surface(go.transform,"Distant").gameObject;a.far.SetActive(false);
            Surface(close,"Hull");Surface(close,"Works");Surface(close,"Yard");
            a.crank=Surface(close,"Crank",new Vector3(1.24f,.97f,-12.1f));
            a.lift=Surface(close,"Lift",new Vector3(0,5,-7.45f));
            a.ropes=Surface(close,"Lines",new Vector3(0,5.93f,-7.45f));
            a.ropes.localScale=new Vector3(1,5.86f,1);
            a.banner=Surface(close,"Flag");a.banner.gameObject.SetActive(false);
            a.bundle=Surface(close,"Bundle");a.bundle.gameObject.SetActive(false);
            a.actors=Child(close,"Crew",Vector3.zero).gameObject;
            a.people=new JourneyArk.Actor[8];
            for(int i=0;i<8;i++) a.people[i]=Character(a.actors.transform,i);
            a.chips=Surface(close,"Chip");a.chips.gameObject.SetActive(false);
            Barrier(go.transform,0,3.7f,0,31,9,10);
            foreach(int side in new[]{-1,1})
            {
                Barrier(go.transform,side*17,4,0,3,9,5);
                Barrier(go.transform,side*6,.48f,-11.6f,2.64f,1.25f,.95f);
                Barrier(go.transform,side*5,2,-7,.58f,5,.6f);
            }
            Barrier(go.transform,0,.66f,-12.1f,2.8f,1.61f,1.15f);
            Barrier(go.transform,-15,.5f,-12,4.23f,1.17f,1.62f);
            Barrier(go.transform,13,.5f,-12,4.23f,1.17f,1.62f);
            Barrier(go.transform,0,1.93f,-8.27f,28.4f,4.84f,2.02f);
            Barrier(go.transform,-17,.5f,-8,4.25f,1.23f,1.65f);
            foreach(var p in new[]{new Vector2(-17.9f,-12),new Vector2(-17.3f,-13),new Vector2(10,-12),new Vector2(15.7f,-11.4f),new Vector2(-4,-11.3f),new Vector2(7.95f,-12.4f)})
                Barrier(go.transform,p.x,.5f,p.y,.86f,1.2f,.86f);
            a.Pose(0,0,0);
            Undo.RegisterCreatedObjectUndo(go,"Place Noah shipyard");
            Selection.activeGameObject=go;
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("Noah shipyard created. Keep the gold work area on flat dry sand. Save the scene.");
        }
        catch{Object.DestroyImmediate(go);throw;}
    }
}
