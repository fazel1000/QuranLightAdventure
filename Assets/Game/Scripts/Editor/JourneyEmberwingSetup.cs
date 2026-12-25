using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.SceneManagement;

public static class JourneyEmberwingSetup
{
    const string Folder="Assets/Game/EmberwingArt";
    const string Indigo="352660", Plum="652F86", Coral="ED4351", Orange="FF8233", Gold="FFCF56", Cream="FFF2B3", Ink="201739";
    [MenuItem("Quran Kids/Enemies/Create Emberwing")]
    static void Create()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) {Debug.LogWarning("Leave Play mode first.");return;}
        var player=SceneManager.GetActiveScene().GetRootGameObjects()
            .SelectMany(g=>g.GetComponentsInChildren<JourneyPlayerCombat>(true)).FirstOrDefault();
        var shader=Shader.Find("Journey/Ember Plumage");
        if(!player || !shader) {Debug.LogError("Open the gameplay scene and check Ember Plumage shader import.");return;}
        // Use the Terrain surface itself, never a ray hit on a roof, tree,
        // another enemy or the water plane. The new bird's home is +3 m.
        Vector3 p=SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView.pivot : player.transform.position+Vector3.forward*8;
        if(!TryTerrainHeight(SceneManager.GetActiveScene(),p,out float terrainY))
        {Debug.LogWarning("No active Terrain under the Scene view pivot. Move the view onto the map and try again.");return;}
        p.y=terrainY+3f;
        if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game","EmberwingArt");
        var mat=MaterialFor("Plumage",shader,0);
        var glow=MaterialFor("Fire",shader,.58f);
        var root=new GameObject("Emberwing");
        root.SetActive(false);
        try
        {
            root.transform.position=p;
            root.AddComponent<NavMeshAgent>().enabled=false;
            root.AddComponent<SphereCollider>().radius=.7f;
            var target=root.AddComponent<JourneySkeletonEnemy>();
            target.playerCombat=player;
            target.hitHeight=0;
            target.effectsSource=root.AddComponent<AudioSource>();
            target.effectsSource.spatialBlend=1;
            target.effectsSource.minDistance=5;
            target.effectsSource.maxDistance=32;
            var b=root.AddComponent<JourneyEmberwing>();
            var m=new Sculpt();
            m.Add(Indigo,0,0,0,.49f,.5f,.64f);
            m.Add(Coral,0,-.055f,.28f,.42f,.43f,.45f);
            m.Add(Gold,0,-.12f,.4f,.33f,.34f,.34f);
            m.Add(Cream,0,-.16f,.45f,.25f,.26f,.3f);
            m.Add(Plum,0,.26f,.29f,.49f,.41f,.42f);
            for(int s=-1;s<=1;s+=2)
            {
                m.Add(Coral,s*.28f,.54f,.11f,.125f,.13f,.43f,31,-s*30,0,.6f);
                m.Add(Orange,s*.21f,.54f,.24f,.105f,.09f,.32f,48,-s*16,0,.65f);
                m.Add(Indigo,s*.208f,.256f,.574f,.246f,.24f,.122f,0,s*21);
                m.Add(Gold,s*.21f,.247f,.637f,.186f,.195f,.098f,0,s*21);
                m.Add(Ink,s*.207f,.246f,.67f,.147f,.158f,.1f,0,s*21);
                m.Add(Cream,s*.175f,.31f,.761f,.046f,.049f,.03f);
                m.Add(Orange,s*.23f,.426f,.624f,.25f,.057f,.069f,0,s*20,s*17);
                m.Add(Coral,s*.415f,.09f,.34f,.066f,.105f,.24f,-20,s*12);
                m.Add(Orange,s*.16f,-.422f,.038f,.1f,.074f,.14f);
            }
            m.Add(Orange,0,.159f,.728f,.133f,.094f,.197f,12,0,0,-.64f);
            m.Add(Gold,0,.192f,.735f,.132f,.069f,.2f,9,0,0,-.7f);
            m.Add(Gold,0,.56f,.562f,.078f,.105f,.065f,32,0,0,.48f);
            b.body=m.Build("Sunmask",root.transform,mat);
            b.core=b.body.GetComponent<Renderer>();
            for(int s=-1;s<=1;s+=2)
            {
                for(int i=0;i<6;i++)
                {
                    float f=i/5f;
                    float length=.73f-.32f*f;
                    m.Add(i<2?Plum:Indigo,s*length*.86f,0,.22f-f*.69f,.071f,.156f,length,0,-s*(78-35*f),-s*7,.7f);
                    m.Add(i<2?Gold:Orange,s*length*.86f,.052f,.22f-f*.69f,.042f,.094f,length*.79f,0,-s*(78-35*f),-s*7,.64f);
                }
                m.Add(Coral,s*.39f,.055f,.05f,.52f,.137f,.38f,0,s*12,s*7);
                m.Add(Orange,s*.37f,.112f,.135f,.468f,.105f,.265f,0,s*12,s*7);
                m.Add(Gold,s*.3f,.14f,.22f,.33f,.084f,.144f,0,s*12,s*7);
                var wing=m.Build(s<0?"Left":"Right",b.body,mat);
                wing.localPosition=new Vector3(s*.36f,.05f,0);
                if(s<0)b.left=wing; else b.right=wing;
            }
            for(int i=-2;i<=2;i++)
            {
                m.Add(i==0?Coral:Plum,i*.128f,0,-.46f,.14f,.079f,.74f-.12f*Mathf.Abs(i),-9,-i*14,0,.52f);
                m.Add(i==0?Gold:Orange,i*.128f,.047f,-.49f,.089f,.056f,.67f-.12f*Mathf.Abs(i),-9,-i*14,0,.58f);
            }
            b.tail=m.Build("Fan",b.body,mat);
            b.tail.localPosition=Vector3.back*.39f;
            b.beak=new GameObject("Muzzle").transform;
            b.beak.SetParent(b.body,false);
            b.beak.localPosition=new Vector3(0,.14f,1.05f);
            m.Add(Orange,0,0,0,1,1,1);
            m.Add(Cream,0,0,0,.72f,.72f,1.16f);
            b.spark=m.Build("Sunfire",b.beak,glow);
            b.fire=Object.Instantiate(b.spark,root.transform,false);
            b.fire.name="Fireball";
            b.fire.localScale=Vector3.one*.175f;
            b.spark.gameObject.SetActive(false);
            b.fire.gameObject.SetActive(false);
            b.trail=b.fire.gameObject.AddComponent<TrailRenderer>();
            b.trail.sharedMaterial=mat;
            b.trail.time=.16f;
            b.trail.startWidth=.29f;
            b.trail.endWidth=.01f;
            b.trail.startColor=new Color(1,.75f,.07f);
            b.trail.endColor=new Color(1,.04f,.02f);
            b.trail.minVertexDistance=.05f;
            var fx=new GameObject("Sun sparks");
            fx.transform.SetParent(root.transform,false);
            b.burst=fx.AddComponent<ParticleSystem>();
            b.burst.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=b.burst.main;
            main.playOnAwake=false;
            main.loop=false;
            main.duration=.5f;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.48f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(1.2f,3.8f);
            main.startSize=new ParticleSystem.MinMaxCurve(.055f,.145f);
            main.startColor=new ParticleSystem.MinMaxGradient(Color.yellow,new Color(1,.18f,.015f));
            var shape=b.burst.shape;
            shape.shapeType=ParticleSystemShapeType.Sphere;
            shape.radius=.08f;
            var emission=b.burst.emission;
            emission.rateOverTime=0;
            emission.SetBursts(new[]{new ParticleSystem.Burst(0,(short)22)});
            var size=b.burst.sizeOverLifetime;
            size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));
            fx.GetComponent<ParticleSystemRenderer>().sharedMaterial=mat;
            root.SetActive(true);
            Undo.RegisterCreatedObjectUndo(root,"Create Emberwing");
            Selection.activeGameObject=root;
        }
        catch {Object.DestroyImmediate(root);throw;}
    }
    static bool TryTerrainHeight(Scene scene, Vector3 position, out float height)
    {
        height=float.NegativeInfinity;
        foreach(var root in scene.GetRootGameObjects())
            foreach(var terrain in root.GetComponentsInChildren<Terrain>(false))
            {
                if(!terrain.enabled || !terrain.terrainData) continue;
                Vector3 origin=terrain.transform.position, size=terrain.terrainData.size;
                Vector3 local=position-origin;
                if(local.x<0 || local.z<0 || local.x>size.x || local.z>size.z) continue;
                height=Mathf.Max(height,terrain.SampleHeight(position)+origin.y);
            }
        return !float.IsNegativeInfinity(height);
    }
    static Material MaterialFor(string name, Shader shader, float glow)
    {
        string path=Folder+"/"+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat) return mat;
        mat=new Material(shader);
        mat.SetFloat("_Flash",glow);
        AssetDatabase.CreateAsset(mat,path);
        return mat;
    }
    sealed class Sculpt
    {
        readonly List<Vector3> pos=new List<Vector3>();
        readonly List<Color32> colors=new List<Color32>();
        readonly List<int> tris=new List<int>();
        public void Add(string hex,float x,float y,float z,float w,float h,float d,float pitch=0,float yaw=0,float roll=0,float taper=0)
        {
            ColorUtility.TryParseHtmlString("#"+hex,out var tint);
            if(PlayerSettings.colorSpace==ColorSpace.Linear) tint=tint.linear;
            var q=Quaternion.Euler(pitch,yaw,roll);
            const int rings=7, sides=12;
            int first=pos.Count;
            for(int i=0;i<=rings;i++)
            {
                float a=i*Mathf.PI/rings;
                float r=Mathf.Sin(a)*(1+taper*Mathf.Cos(a));
                for(int j=0;j<sides;j++)
                {
                    float u=j*2*Mathf.PI/sides;
                    pos.Add(new Vector3(x,y,z)+q*new Vector3(w*r*Mathf.Cos(u),h*r*Mathf.Sin(u),d*Mathf.Cos(a)));
                    colors.Add(tint);
                    if(i==rings) continue;
                    int l=first+i*sides+j, k=first+i*sides+(j+1)%sides;
                    if(i>0){tris.Add(l);tris.Add(l+sides);tris.Add(k);}
                    if(i<rings-1){tris.Add(k);tris.Add(l+sides);tris.Add(k+sides);}
                }
            }
        }
        public Transform Build(string name,Transform parent,Material mat)
        {
            string path=Folder+"/"+name+".asset";
            Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh)
            {
                mesh=new Mesh{name=name};
                mesh.SetVertices(pos);
                mesh.SetColors(colors);
                mesh.SetTriangles(tris,0);
                mesh.RecalculateNormals();
                AssetDatabase.CreateAsset(mesh,path);
            }
            pos.Clear(); colors.Clear(); tris.Clear();
            var obj=new GameObject(name);
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial=mat;
            return obj.transform;
        }
    }
}
