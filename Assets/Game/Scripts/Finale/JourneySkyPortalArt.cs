using System.Collections.Generic;
using UnityEngine;

// A fantasy architectural landmark, assembled once: lapis, gold, ivory and floating light.
internal sealed class JourneySkyPortalArt
{
    private readonly Transform root, orbit;
    private readonly Material stone, trim, ivory, crystal, light, surface;
    private readonly List<Material> mats = new List<Material>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly Transform[] motes = new Transform[24];
    private readonly Transform[] gems = new Transform[6];
    private readonly Light beacon;
    private float openness;
    internal JourneySkyPortalArt(Transform parent, Shader solid, Shader portal)
    {
        root=parent;
        stone=Mat(solid,new Color(.08f,.18f,.31f),0); trim=Mat(solid,new Color(1f,.65f,.16f),.2f);
        ivory=Mat(solid,new Color(.82f,.86f,.77f),.06f); crystal=Mat(solid,new Color(.12f,.75f,.82f),.32f);
        light=Mat(solid,new Color(.62f,.98f,.95f),1f); surface=new Material(portal);mats.Add(surface);
        // Low, walkable-looking dais (decorative; feet stay on the original terrain).
        Part(PrimitiveType.Cylinder,"Lapis foundation",root,stone,new Vector3(0,.01f,0),new Vector3(8.7f,.13f,8.7f));
        Part(PrimitiveType.Cylinder,"Gilded rim",root,trim,new Vector3(0,.13f,0),new Vector3(8.45f,.035f,8.45f));
        Part(PrimitiveType.Cylinder,"Ivory courtyard",root,ivory,new Vector3(0,.18f,0),new Vector3(8.08f,.035f,8.08f));
        // Decorative inlays in the platform, no physical obstruction.
        Transform floor=Group("Star mosaic",root);floor.localPosition=new Vector3(0,.231f,0);floor.localRotation=Quaternion.Euler(90,0,0);
        Ring(floor,2.7f,.045f,trim); Ring(floor,3.8f,.035f,trim);
        for(int i=0;i<8;i++) { float a=i*Mathf.PI/4;var p=Part(PrimitiveType.Cube,"Mosaic ray",root,trim,new Vector3(Mathf.Sin(a)*3.2f,.225f,Mathf.Cos(a)*3.2f),new Vector3(.075f,.018f,.85f));p.localRotation=Quaternion.Euler(0,i*45,0); }
        // Four ornamental lantern pylons leave both approaches open.
        for(int i=0;i<4;i++)
        {
            float sx=i%2==0?-1:1, sz=i<2?-1:1; Vector3 p=new Vector3(sx*3.25f,0,sz*1.65f);
            Part(PrimitiveType.Cylinder,"Pylon foot",root,stone,p+Vector3.up*.27f,new Vector3(.90f,.14f,.90f));
            Part(PrimitiveType.Cylinder,"Pylon shaft",root,ivory,p+Vector3.up*.82f,new Vector3(.56f,.58f,.56f));
            Part(PrimitiveType.Cylinder,"Pylon capital",root,trim,p+Vector3.up*1.45f,new Vector3(.81f,.12f,.81f));
            var j=Part(PrimitiveType.Sphere,"Lantern pearl",root,light,p+Vector3.up*1.72f,new Vector3(.43f,.50f,.43f));
        }
        Transform arch=Group("Celestial gate",root);arch.localPosition=new Vector3(0,3.45f,0);
        Ring(arch,3.04f,.24f,stone);Ring(arch,3.25f,.095f,trim);Ring(arch,2.83f,.09f,trim);
        Transform front=Group("Front luminous seal",arch);front.localPosition=new Vector3(0,0,-.17f);Ring(front,2.95f,.055f,light);
        Transform back=Group("Back luminous seal",arch);back.localPosition=new Vector3(0,0,.17f);Ring(back,2.95f,.055f,light);
        Disc(arch,2.87f,surface);
        orbit=Group("Orbit of stars",arch);Ring(orbit,3.66f,.035f,trim);
        for(int i=0;i<12;i++)
        {
            float a=i*Mathf.PI/6; Vector3 p=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*3.45f;
            if(p.y< -3.1f) continue;
            var badge=Part(PrimitiveType.Cube,"Golden geometric carving",arch,trim,p,new Vector3(.22f,.22f,.3f));badge.localRotation=Quaternion.Euler(0,0,i*30+45);
        }
        for(int i=0;i<gems.Length;i++)
        {
            float a=(i*60+30)*Mathf.Deg2Rad;Vector3 p=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*3.68f;
            var g=Part(PrimitiveType.Cube,"Floating crystal",orbit,crystal,p,new Vector3(.27f,.42f,.27f));g.localRotation=Quaternion.Euler(32,45,38+i*60);gems[i]=g;
        }
        for(int i=0;i<motes.Length;i++) motes[i]=Part(PrimitiveType.Sphere,"Light mote",arch,light,Vector3.zero,Vector3.one*.07f);
        var gl=new GameObject("Gate glow",typeof(Light));gl.transform.SetParent(arch,false);beacon=gl.GetComponent<Light>();beacon.type=LightType.Point;beacon.color=new Color(.27f,.85f,1f);beacon.range=12f;beacon.intensity=0;beacon.shadows=LightShadows.None;
        surface.SetFloat("_Open",0);
    }
    private Material Mat(Shader shader,Color c,float g){var m=new Material(shader);m.SetColor("_Color",c);m.SetFloat("_Glow",g);mats.Add(m);return m;}
    private static Transform Group(string name,Transform p){var o=new GameObject(name);o.transform.SetParent(p,false);return o.transform;}
    private static Transform Part(PrimitiveType shape,string name,Transform p,Material m,Vector3 pos,Vector3 scale)
    {
        var o=GameObject.CreatePrimitive(shape);o.name=name;o.transform.SetParent(p,false);o.transform.localPosition=pos;o.transform.localScale=scale;
        var c=o.GetComponent<Collider>();if(c){c.enabled=false;Object.Destroy(c);}var r=o.GetComponent<Renderer>();r.sharedMaterial=m;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;return o.transform;
    }
    private void MeshObject(string name,Transform parent,Mesh mesh,Material mat)
    {var o=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));o.transform.SetParent(parent,false);o.GetComponent<MeshFilter>().sharedMesh=mesh;o.GetComponent<MeshRenderer>().sharedMaterial=mat;meshes.Add(mesh);}
    private void Ring(Transform parent,float radius,float tube,Material material)
    {
        const int M=72,N=10;var v=new Vector3[M*N];var t=new List<int>(M*N*6);
        for(int i=0;i<M;i++)for(int j=0;j<N;j++) {float a=2*Mathf.PI*i/M,b=2*Mathf.PI*j/N,r=radius+tube*Mathf.Cos(b);int k=i*N+j;v[k]=new Vector3(r*Mathf.Cos(a),r*Mathf.Sin(a),tube*Mathf.Sin(b));int m=((i+1)%M)*N+j,p=i*N+(j+1)%N,q=((i+1)%M)*N+(j+1)%N;t.Add(k);t.Add(m);t.Add(p);t.Add(p);t.Add(m);t.Add(q);}
        var mesh=new Mesh{name="Portal ornamental torus"};mesh.vertices=v;mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();MeshObject("Ring",parent,mesh,material);
    }
    private void Disc(Transform parent,float radius,Material material)
    {const int N=96;var v=new Vector3[N+1];var uv=new Vector2[N+1];var t=new List<int>();uv[0]=new Vector2(.5f,.5f);for(int i=0;i<N;i++){float a=i*2*Mathf.PI/N;var p=new Vector2(Mathf.Cos(a),Mathf.Sin(a));v[i+1]=p*radius;uv[i+1]=p*.5f+Vector2.one*.5f;t.Add(0);t.Add(i+1);t.Add((i+1)%N+1);}var m=new Mesh{name="Portal veil"};m.vertices=v;m.uv=uv;m.SetTriangles(t,0);m.RecalculateBounds();MeshObject("Animated sky veil",parent,m,material);}
    internal void Animate(bool unlocked,float dt,float time)
    {
        openness=Mathf.MoveTowards(openness,unlocked?1f:0f,dt*.65f);surface.SetFloat("_Open",openness);beacon.intensity=openness*2.7f;
        orbit.localRotation=Quaternion.Euler(0,0,Mathf.Sin(time*.26f)*10f);
        for(int i=0;i<gems.Length;i++){gems[i].Rotate(Vector3.up,dt*29f,Space.Self);gems[i].gameObject.SetActive(unlocked);}
        for(int i=0;i<motes.Length;i++){var m=motes[i];float a=time*(.36f+i%3*.07f)+i*2*Mathf.PI/motes.Length;float r=3.1f+.45f*Mathf.Sin(time*.72f+i);m.localPosition=new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,.42f*Mathf.Sin(a*2));m.gameObject.SetActive(unlocked && m.localPosition.y>-3.24f);}
    }
    internal void Dispose(){foreach(var m in mats)if(m)Object.Destroy(m);foreach(var m in meshes)if(m)Object.Destroy(m);}
}
