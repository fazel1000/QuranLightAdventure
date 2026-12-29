using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

internal static partial class TimberArkBuilder
{
    const string Folder="Assets/Game/TimberArk/";
    const string Art="Assets/Hodaart/ModularBoysCharacters/";
    static T Load<T>(string path) where T:Object
    {
        var item=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!item)throw new FileNotFoundException(path);
        return item;
    }
    static T Bake<T>(T value,string file) where T:Object
    {
        string path=Folder+file;
        T previous=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!previous){AssetDatabase.CreateAsset(value,path);return value;}
        EditorUtility.CopySerialized(value,previous);EditorUtility.SetDirty(previous);
        Object.DestroyImmediate(value);return previous;
    }
    static Dictionary<string,Mesh> Geometry()
    {
        var result=new Dictionary<string,Mesh>();
        using var file=File.OpenRead(Folder+"Editor/Timber.bytes");
        using var gzip=new GZipStream(file,CompressionMode.Decompress);
        using var br=new BinaryReader(gzip);
        int count=br.ReadInt32();
        for(int k=0;k<count;k++)
        {
            string title=Encoding.ASCII.GetString(br.ReadBytes(br.ReadInt32()));
            int n=br.ReadInt32(),nt=br.ReadInt32();
            var v=new Vector3[n];var uv=new Vector2[n];var normals=new Vector3[n];var faces=new int[nt];
            for(int i=0;i<n;i++)
            {
                v[i]=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
                uv[i]=new Vector2(br.ReadSingle(),br.ReadSingle());
                normals[i]=new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
            }
            for(int i=0;i<nt;i++)faces[i]=br.ReadInt32();
            var mesh=new Mesh{name=title,vertices=v,normals=normals,uv=uv,triangles=faces};
            mesh.RecalculateTangents();mesh.RecalculateBounds();
            result.Add(title,Bake(mesh,title+".asset"));
        }
        return result;
    }
    static Material Finish(bool far)
    {
        var lit=Shader.Find("Universal Render Pipeline/Lit");
        if(!lit)throw new InvalidOperationException("URP Lit is required.");
        var m=new Material(lit){name=far?"Distant wood":"Oiled cedar",enableInstancing=true};
        m.SetTexture("_BaseMap",Load<Texture2D>(Folder+"Cedar.png"));
        m.SetFloat("_Smoothness",.18f);m.SetFloat("_Metallic",0);
        if(!far)
        {
            string path=Folder+"CedarNormal.png";
            var imp=(TextureImporter)AssetImporter.GetAtPath(path);
            if(imp.textureType!=TextureImporterType.NormalMap || imp.sRGBTexture || imp.convertToNormalmap)
            {
                imp.textureType=TextureImporterType.NormalMap;imp.sRGBTexture=false;
                imp.convertToNormalmap=false;imp.SaveAndReimport();
            }
            m.SetTexture("_BumpMap",Load<Texture2D>(path));m.SetFloat("_BumpScale",.83f);
            m.EnableKeyword("_NORMALMAP");
        }
        return Bake(m,far?"TimberFar.mat":"TimberNear.mat");
    }
    static void Assign(Transform part,Mesh mesh,Material material)
    {
        if(!part)throw new InvalidOperationException("The V3 workshop was customized. Missing "+mesh.name);
        part.GetComponent<MeshFilter>().sharedMesh=mesh;
        part.GetComponent<MeshRenderer>().sharedMaterial=material;
    }
    static AnimationClip Clip(string id)
    {
        var clip=Load<AnimationClip>(Art+"Animations/"+id+".anim");
        if(!clip.humanMotion)throw new InvalidOperationException("Humanoid clip expected: "+id);
        return clip;
    }
    static TimberCrew.Performance Inspector(JourneyArk site,int index,Vector3 from,Vector3 to,bool alternate)
    {
        var actor=site.people[index];
        string model=actor.elder?"Old Man":"Man";
        var avatar=AssetDatabase.LoadAllAssetsAtPath(Art+"Models/"+model+".fbx").OfType<Avatar>()
            .FirstOrDefault(v=>v.isHuman && v.isValid);
        if(!avatar)throw new InvalidOperationException("Check the Humanoid avatar for "+model);
        Transform body=actor.joints[0];
        while(body.parent && body.parent!=actor.root)body=body.parent;
        if(body.parent!=actor.root)throw new InvalidOperationException("Unexpected skeleton root");
        var animator=body.GetComponent<Animator>();
        if(!animator)animator=body.gameObject.AddComponent<Animator>();
        animator.avatar=avatar;animator.applyRootMotion=false;
        animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
        actor.root.localPosition=from;
        actor.tool.gameObject.SetActive(false);
        return new TimberCrew.Performance{actor=index,animator=animator,from=from,to=to,
            wait=Clip(alternate?"Idle_B":"Idle_A"),walk=Clip(alternate?"Walk_B":"Walk_A")};
    }
    static void Bench(Transform parent,float x,float z)
    {
        var c=parent.gameObject.AddComponent<BoxCollider>();
        c.center=new Vector3(x,.78f,z);c.size=new Vector3(3.21f,1.56f,1.05f);
    }
    static void Convert(JourneyArk site)
    {
        var m=Geometry();var near=Finish(false);var far=Finish(true);
        Assign(site.near.transform.Find("Hull"),m["Frame"],near);
        Assign(site.near.transform.Find("Works"),m["Stage"],near);
        Assign(site.near.transform.Find("Yard"),m["Workshop"],near);
        Assign(site.far.transform,m["Horizon"],far);
        site.portrait=Load<Texture2D>(Folder+"HalfArk.png");
        // The mission's player-carried bundle and supply stack stay intact.
        foreach(var board in site.lumber)if(board)Object.DestroyImmediate(board.gameObject);
        site.lumber=Array.Empty<Transform>();
        var carrier=site.people[9];
        Object.DestroyImmediate(carrier.root.gameObject);
        // Keep stable dialogue / guide indices for both editions. No porter renderer, rig, AI or tool.
        var reserved=new GameObject("Reserved index").transform;
        reserved.SetParent(site.actors.transform,false);
        reserved.localPosition=Vector3.down*1000;reserved.gameObject.SetActive(false);
        site.people[9]=new JourneyArk.Actor{root=reserved};
        foreach(var c in site.GetComponents<BoxCollider>())
            if(Mathf.Abs(c.center.z+24.5f)<.02f && Mathf.Abs(c.size.x-3.36f)<.03f)Object.DestroyImmediate(c);
        Bench(site.transform,-27,-20.6f);Bench(site.transform,27,-20.6f);Bench(site.transform,-16,-25);
        site.timberCrew=site.gameObject.AddComponent<TimberCrew>();
        site.timberCrew.cast=new[]{
            Inspector(site,4,new Vector3(-27,0,-18.72f),new Vector3(-22.5f,0,-18.72f),true),
            Inspector(site,6,new Vector3(22.5f,0,-18.72f),new Vector3(27,0,-18.72f),false),
            Inspector(site,8,new Vector3(-17.75f,0,-23.68f),new Vector3(-13.1f,0,-23.68f),true),
            Inspector(site,7,new Vector3(12,6.4f,-13.87f),new Vector3(12,6.4f,-13.87f),false)
        };
        site.Pose(0,0,0);
        EditorUtility.SetDirty(site);AssetDatabase.SaveAssets();
    }
    [MenuItem("Quran Kids/Noah/Create half-built timber ark",false,1801)]
    static void FromQuranKids(){Build();}

    [MenuItem("CONTEXT/JourneyArk/Create half-built timber ark")]
    static void FromInspector(MenuCommand command)
    {
        if(command.context is JourneyArk site)Selection.activeGameObject=site.gameObject;
        Build();
    }

    [MenuItem("Tools/Journey/Noah/Create half-built timber ark")]
    static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var scene=SceneManager.GetActiveScene();
        var options=scene.GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<JourneyArk>(true)).ToArray();
        var chosen=Selection.activeTransform;
        var source=chosen?chosen.GetComponentInParent<JourneyArk>():null;
        if(!source || source.gameObject.scene!=scene || source.timberCrew)source=options.FirstOrDefault(x=>!x.timberCrew);
        if(!source || source.people==null || source.people.Length!=11 || !source.portrait)
        {
            EditorUtility.DisplayDialog("Timber ark","Build a V3 shipyard in this scene first. Then select its root or a separate empty ArkPoint on a flat shore.","OK");
            return;
        }
        bool separate=chosen && chosen.name=="ArkPoint" && chosen.gameObject.scene==scene;
        var pos=separate?chosen.position:source.transform.position;
        var yaw=separate?Quaternion.Euler(0,chosen.eulerAngles.y,0):source.transform.rotation;
        if(separate && options.Any(y=>Vector3.Distance(y.transform.position,pos)<105))
        {
            EditorUtility.DisplayDialog("Timber ark","The second shore marker is too close to an existing site. Leave at least 105 metres between centres, or select V3 to replace it.","OK");
            return;
        }
        if(!separate && !EditorUtility.DisplayDialog("Half-built shipyard",
            "Replace "+source.name+" here with its timber variant? Undo is available. Select a separate ArkPoint instead to keep both ships.","Replace","Cancel"))return;
        var go=Object.Instantiate(source.gameObject,pos,yaw,source.transform.parent);
        try
        {
            go.name="Noah | Half-built timber ark";
            var site=go.GetComponent<JourneyArk>();
            if(separate)site.siteId=options.Max(x=>x.siteId)+1;
            Convert(site);go.SetActive(true);
        }
        catch{Object.DestroyImmediate(go);throw;}
        Undo.RegisterCreatedObjectUndo(go,"Timber ark");
        if(!separate)Undo.DestroyObjectImmediate(source.gameObject);
        Selection.activeGameObject=go;
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
