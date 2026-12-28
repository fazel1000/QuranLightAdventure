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
    const string Dir = "Assets/Game/Noah/BakedV3/";
    const string Source = "Assets/Game/Noah/Editor/ShipyardV3.bytes";
    static readonly Dictionary<string,Mesh> meshes = new Dictionary<string,Mesh>();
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
        if(!AssetDatabase.IsValidFolder(Dir.TrimEnd('/'))) AssetDatabase.CreateFolder("Assets/Game/Noah","BakedV3");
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
            imp.mipmapEnabled=true; imp.maxTextureSize=1024; imp.wrapMode=TextureWrapMode.Clamp;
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
                var normals=new Vector3[points.Length];
                for(int i=0;i<points.Length;i++)
                {
                    points[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    normals[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                }
                for(int i=0;i<tris.Length;i++)tris[i]=reader.ReadInt32();
                var mesh=new Mesh{name=name,vertices=points,uv=uv,normals=normals,triangles=tris};
                mesh.RecalculateBounds();
                meshes[name]=Store(mesh,name+".asset");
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
        r.sharedMaterial=name=="Veil"?light:paint;
        Configure(r,false);
        return tr;
    }
    const string Models="Assets/Hodaart/ModularBoysCharacters/";
    static readonly string[] Skins={
        "Man_01_Ochre","Ancient flood-era boat builder atlas","Man_03_Sage",
        "Ivory linen, umber trousers, chestnut vest","Ancient Shepherd Garment Texture Atlas",
        "Ancient shepherd clothing texture atlas","Man_05_Teal","Man_06_Ivory",
        "Man_02_Sky","Man_Indigo","Prophet - Color"
    };
    static readonly int[] X={-7,7,-21,21,-16,-6,6,12,22,9,-2};
    static readonly string[] Tools={"Hammer","Saw","Plane","Hammer","Saw","Hammer","Plane","Saw","Hammer","Plank","Staff"};
    static T Require<T>(string file) where T:Object
    {
        var obj=AssetDatabase.LoadAssetAtPath<T>(file);
        if(!obj)throw new FileNotFoundException("Missing shipyard dependency "+file);
        return obj;
    }
    // Cap only workshop copies. Preserve the original Hodaart import settings for the rest of the game.
    static Texture2D Fabric(string path,int i)
    {
        var original=Require<Texture2D>(path);
        if(Mathf.Max(original.width,original.height)<=1024)return original;
        string copy=Dir+"Cloth"+i+".png";
        File.Copy(path,copy,true);
        AssetDatabase.ImportAsset(copy,ImportAssetOptions.ForceSynchronousImport);
        var importer=(TextureImporter)AssetImporter.GetAtPath(copy);
        importer.mipmapEnabled=true;importer.maxTextureSize=1024;importer.isReadable=false;
        importer.textureCompression=TextureImporterCompression.Compressed;
        importer.SaveAndReimport();
        return Require<Texture2D>(copy);
    }
    static JourneyArk.Actor Character(Transform actors,int i)
    {
        bool elder=i==1 || i==3 || i==4 || i==5;
        string model=i==10?"Prophet":elder?"Old Man":"Man";
        var place=new Vector3(X[i],i>=4 && i<9?6.4f:0,i==10?-27:i==9?-23.87f:i<4?-20.6f+.55f*(elder?1.75f/1.1f:1.5f):-14.7f+.55f*(elder?1.75f/1.1f:1.5f));
        var root=Child(actors,i==10?"Noah - peace be upon him":model+" | "+Tools[i]+" "+i,place);
        var body=Object.Instantiate(Require<GameObject>(Models+"Models/"+model+".fbx"),root,false);
        var animator=body.GetComponent<Animator>();
        if(animator)Object.DestroyImmediate(animator);
        var rig=body.GetComponentsInChildren<Transform>(true);
        Transform Bone(string name)
        {
            var bone=Array.Find(rig,x=>x.name==name || x.name.EndsWith(":"+name,StringComparison.Ordinal));
            if(!bone)throw new InvalidOperationException(model+" missing bone "+name);
            return bone;
        }
        var joints=Array.ConvertAll(JourneyArk.Bones, name=>Bone(name));
        var front=Vector3.ProjectOnPlane(Bone("LeftToeBase").position+Bone("RightToeBase").position-
            Bone("LeftFoot").position-Bone("RightFoot").position,root.up);
        body.transform.rotation=Quaternion.FromToRotation(front,root.forward)*body.transform.rotation;
        float scale=i==10 || elder?1.75f:1.35f;
        float ratio=scale/(i==10?1.14f:elder?1.1f:.9f);
        body.transform.localScale=Vector3.one*scale;
        var r=body.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var material=new Material(paint){name=Skins[i]};
        material.SetTexture("_BaseMap",Fabric(Models+"Textures/"+model+"/"+Skins[i]+".png",i));
        r.sharedMaterial=Store(material,"Cloth"+i+".mat");
        Configure(r,false);r.quality=SkinQuality.Bone2;r.updateWhenOffscreen=false;
        var bounds=r.localBounds;bounds.Expand(bounds.size*.52f);r.localBounds=bounds;
        var tool=Surface(root,Tools[i]);tool.localScale=Vector3.one*ratio;
        // Curl the gripping fingers toward the palm in the hand's own bind frame.
        for(int hand=0;hand<2;hand++)
        {
            if(hand==0 && i!=9)continue;
            string prefix=hand==0?"LeftHand":"RightHand";
            var palm=Bone(prefix);
            Vector3 inward=Vector3.ProjectOnPlane(-root.up,Bone(prefix+"Middle1").position-palm.position).normalized;
            Vector3 axis=Vector3.Cross((Bone(prefix+"Middle1").position-palm.position).normalized,inward);
            foreach(string digit in new[]{"Index","Middle","Ring","Pinky"})
            for(int phalanx=1;phalanx<=3;phalanx++)
            {
                var part=Bone(prefix+digit+phalanx);
                part.rotation=Quaternion.AngleAxis((i==9?16:phalanx==1?23:43),axis)*part.rotation;
            }
        }
        if(i==10)
        {
            var veil=Surface(root,"Veil");
            veil.localPosition=root.InverseTransformPoint(joints[2].position)+new Vector3(0,.101f,.175f)*ratio;
            veil.localScale=Vector3.one*ratio;
            veil.SetParent(joints[2],true);
        }
        root.localRotation=Quaternion.Euler(0,i==10?90:180,0);
        var source=root.gameObject.AddComponent<AudioSource>();
        source.spatialBlend=.86f;source.rolloffMode=AudioRolloffMode.Linear;
        source.minDistance=1.5f;source.maxDistance=14;source.playOnAwake=false;
        return new JourneyArk.Actor{root=root,joints=joints,body=r,ratio=ratio,elder=elder,tool=tool,
            sound=source,rest=Array.ConvertAll(joints,x=>x.localRotation),hip=joints[0].localPosition,
            right=Mathf.Sign(root.InverseTransformPoint(joints[6].position).x)};
    }
    static AudioClip Sound(string key)=>Require<AudioClip>("Assets/Game/Noah/Audio/"+key+".ogg");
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

    [MenuItem("Tools/Journey/Noah/Build or upgrade coastal shipyard V3")]
    static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var scene=SceneManager.GetActiveScene();
        Button low=null;JourneyArk previous=null;
        foreach(var root in scene.GetRootGameObjects())
        {
            var old=root.GetComponentInChildren<JourneyArk>(true);
            if(old)previous=old;
            foreach(var b in root.GetComponentsInChildren<Button>(true))
                if(b.name=="Low Quality")low=b;
        }
        if(previous && previous.template)low=previous.template;
        if(!low || !low.GetComponentInChildren<TMPro.TMP_Text>(true))
        {Debug.LogError("Open First Grade of Elementary School with the Low Quality button first.");return;}
        Vector3 point;Quaternion yaw;
        if(previous)
        {
            if(!EditorUtility.DisplayDialog("Replace shipyard?",
                "Replace the selected scene’s existing shipyard at its current origin? Local changes to its children will be replaced. Undo is available.","Replace","Cancel"))return;
            point=previous.transform.position;yaw=Quaternion.Euler(0,previous.transform.eulerAngles.y,0);
        }
        else if(!Spot(out point,out yaw))
        {EditorUtility.DisplayDialog("Noah","Aim the Scene view at a flat beach or select an empty named ArkPoint at sand level.","OK");return;}
        // Only sample placement. Never modify TerrainData or flatten the beach.
        var terrain=Terrain.activeTerrains;
        float error=0;
        int measured=0;
        for(int k=-4;k<=4;k++)
        for(int j=-8;j<=-4;j++)
        {
            Vector3 sample=point+yaw*new Vector3(k*6.1f,0,j*4);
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
        if((measured<45 || error>.38f) && !EditorUtility.DisplayDialog("Check workshop ground",
            "The work area may be uneven or outside the terrain. Check the gold rectangle before saving. No terrain changes will be made.",
            "Place anyway","Cancel"))return;
        Bake();
        var go=new GameObject("Noah | Shipyard V3");
        try
        {
            go.transform.SetPositionAndRotation(point,yaw);
            var a=go.AddComponent<JourneyArk>();a.template=low;
            a.portrait=Require<Texture2D>("Assets/Game/Noah/ArkPortrait.png");
            var close=Child(go.transform,"Working shipyard",Vector3.zero);
            a.near=close.gameObject;
            a.far=Surface(go.transform,"Distant").gameObject;a.far.SetActive(false);
            Surface(close,"Hull");Surface(close,"Works");Surface(close,"Yard");
            if(previous){a.combat=previous.combat;a.siteId=previous.siteId;a.reward=previous.reward;}
            a.crank=Surface(close,"Crank",new Vector3(1.24f,.97f,-18));
            a.lift=Surface(close,"Lift",new Vector3(0,5,-18.72f));
            a.ropes=Surface(close,"Lines",new Vector3(0,5.93f,-18.72f));
            a.ropes.localScale=new Vector3(1,12.99f,1);
            a.banner=Surface(close,"Flag");a.banner.gameObject.SetActive(false);
            a.bundle=Surface(close,"Bundle");a.bundle.gameObject.SetActive(false);
            a.actors=Child(close,"Crew",Vector3.zero).gameObject;
            a.people=new JourneyArk.Actor[11];
            for(int i=0;i<11;i++)a.people[i]=Character(a.actors.transform,i);
            a.lumber=new Transform[5];
            for(int i=0;i<5;i++)a.lumber[i]=Surface(close,"Plank");
            a.chips=Surface(close,"Chip");a.chips.gameObject.SetActive(false);
            a.knock=Sound("Hammer");a.mallet=Sound("Mallet");a.saw=Sound("Saw");
            a.winch=Sound("Winch");a.timber=Sound("Timber");
            a.speech=new AudioClip[18];
            for(int lang=0;lang<3;lang++)
            for(int j=0;j<6;j++)
            {
                int index=6*lang+j;
                if(previous && previous.speech!=null && previous.speech.Length>index)
                    a.speech[index]=previous.speech[index];
                string key=(lang==1?"en":lang==0?"fa":"ar")+j;
                if(!a.speech[index])a.speech[index]=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Noah/Audio/"+key+".ogg");
            }
            Barrier(go.transform,0,5,0,59,11,19);
            foreach(int side in new[]{-1,1})
            {
                Barrier(go.transform,side*34,6,0,9,11,13);
                Barrier(go.transform,side*41,8,0,6,11,6);
                foreach(int x in new[]{7,21})Barrier(go.transform,side*x,.77f,-20.6f,3.15f,1.55f,1.05f);
            }
            Barrier(go.transform,0,.66f,-20.6f,2.8f,1.61f,1.15f);
            Barrier(go.transform,-15,.5f,-20.6f,4.23f,1.17f,1.62f);
            Barrier(go.transform,14,.5f,-20.6f,4.23f,1.17f,1.62f);
            Barrier(go.transform,0,3,-14.28f,56.4f,6.4f,2.46f);
            Barrier(go.transform,0,6.30f,-16.65f,56.4f,.20f,2.36f);
            Barrier(go.transform,0,7.12f,-15.23f,56.4f,1.48f,.16f);
            Barrier(go.transform,0,7.04f,-17.78f,18.42f,1.38f,.12f);
            foreach(int side in new[]{-1,1})
            {
                Barrier(go.transform,19.4f*side,7.04f,-17.78f,17.21f,1.38f,.12f);
                Barrier(go.transform,28*side,7.04f,-16.55f,.18f,1.38f,2.58f);
                Barrier(go.transform,10*side,2.95f,-18.43f,1.48f,5.9f,1.73f);
                Barrier(go.transform,side<0?9:18.45f,.54f,-24.5f,3.36f,1.08f,.77f);
            }
            foreach(float x in new[]{-17.7f,-18.4f,-12.4f,17,18,4})
                Barrier(go.transform,x,.5f,x==-18.4f || x==18?-21.1f:-20.6f,.84f,1.2f,.84f);
            a.Pose(0,0,0);
            AssetDatabase.SaveAssets();
            Undo.RegisterCreatedObjectUndo(go,"Place Noah shipyard");
            if(previous)Undo.DestroyObjectImmediate(previous.gameObject);
            Selection.activeGameObject=go;
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("Noah shipyard created. Keep the gold work area on flat dry sand. Save the scene.");
        }
        catch{Object.DestroyImmediate(go);throw;}
    }
}
