using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Handcrafted, non-realistic floating crystal focus with reusable magical VFX.
internal sealed class JourneyNoorPulseVisual
{
    private readonly GameObject root, held, effect;
    private readonly Transform core, orbit, impact, sparks;
    private readonly LineRenderer aura, streak;
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly Material teal, gold, dark, gem, glow, pulseMat;
    private readonly Transform[] motes = new Transform[7];
    private float effectAge = 1f, spin;
    private Vector3 endPoint;
    private bool burst;
    private static readonly Color Mint = new Color(.22f, 1f, .88f, 1f);
    private static readonly Color Warm = new Color(1f, .74f, .22f, 1f);

    internal JourneyNoorPulseVisual(Shader shader, Shader lineShader, Scene scene)
    {
        root = new GameObject("Noor Pulse Art and VFX"); SceneManager.MoveGameObjectToScene(root, scene);
        held = Group("Crystal Focus", root.transform);
        dark = Mat(shader, new Color(.095f,.18f,.31f), .04f);
        gold = Mat(shader, new Color(1f,.60f,.10f), .12f);
        teal = Mat(shader, new Color(.03f,.52f,.61f), .08f);
        gem = Mat(shader, new Color(.09f,.91f,.86f), .55f);
        glow = Mat(shader, new Color(.60f,1f,.92f), 1.15f);
        // All dimensions are stylized Unity model units, not a physical object specification.
        Part(PrimitiveType.Capsule, "Pearl grip", held.transform, dark, new Vector3(0,-.015f,-.015f), new Vector3(.105f,.10f,.105f), Quaternion.identity);
        Part(PrimitiveType.Sphere, "Golden pommel", held.transform, gold, new Vector3(0,-.115f,-.015f), new Vector3(.13f,.073f,.13f), Quaternion.identity);
        Part(PrimitiveType.Sphere, "Turquoise shell", held.transform, teal, new Vector3(0,.053f,.045f), new Vector3(.20f,.17f,.27f), Quaternion.identity);
        Part(PrimitiveType.Sphere, "Gold collar", held.transform, gold, new Vector3(0,.055f,.145f), new Vector3(.22f,.19f,.095f), Quaternion.identity);
        Part(PrimitiveType.Sphere, "Rear medallion", held.transform, gold, new Vector3(0,.045f,-.08f), new Vector3(.14f,.14f,.055f), Quaternion.identity);
        Part(PrimitiveType.Sphere, "Rear light", held.transform, glow, new Vector3(0,.045f,-.108f), Vector3.one*.061f, Quaternion.identity);
        orbit = Group("Orbiting golden runes", held.transform).transform;
        orbit.localPosition = new Vector3(0,.055f,.205f);
        MakeRing(orbit, gold, .112f, .018f);
        var inner = Group("Inner luminous halo", orbit).transform; inner.localPosition = new Vector3(0,0,.026f);
        MakeRing(inner, glow, .084f, .008f);
        core = Group("Floating faceted crystal", held.transform).transform;
        core.localPosition = new Vector3(0,.055f,.23f);
        var crystal = new GameObject("Mint crystal", typeof(MeshFilter), typeof(MeshRenderer));
        crystal.transform.SetParent(core,false);
        crystal.GetComponent<MeshFilter>().sharedMesh = CrystalMesh();
        crystal.GetComponent<MeshRenderer>().sharedMaterial = gem;
        for (int i = 0; i < 4; i++)
        {
            float angle = (i*90f+45f)*Mathf.Deg2Rad;
            var p = new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f)*.125f;
            Part(PrimitiveType.Sphere,"Rune",orbit,glow,p,new Vector3(.033f,.033f,.033f),Quaternion.identity);
        }
        pulseMat = new Material(lineShader); materials.Add(pulseMat);
        effect = Group("Pulse light", root.transform);
        aura = Line(effect.transform, "Mint sweep", .080f, Mint);
        streak = Line(effect.transform, "Golden core", .032f, Warm);
        sparks = Group("Impact motes", effect.transform).transform;
        impact = Group("Impact halo", sparks).transform;
        MakeRing(impact, glow, .12f, .012f);
        for (int i=0;i<motes.Length;i++)
            motes[i] = Part(PrimitiveType.Sphere,"Spark "+i,sparks,i%2==0?glow:gold,Vector3.zero,Vector3.one*.046f,Quaternion.identity);
        held.SetActive(false); effect.SetActive(false);
    }

    private Material Mat(Shader shader, Color tint, float strength)
    {
        Material m = new Material(shader); m.SetColor("_Color",tint); m.SetFloat("_Glow",strength); materials.Add(m); return m;
    }

    private static GameObject Group(string name, Transform parent)
    {
        var g = new GameObject(name); g.transform.SetParent(parent,false); return g;
    }
    private static Transform Part(PrimitiveType type, string name, Transform parent, Material material,
        Vector3 position, Vector3 scale, Quaternion rotation)
    {
        GameObject g = GameObject.CreatePrimitive(type); g.name = name;
        var collider = g.GetComponent<Collider>();
        if (collider) { collider.enabled = false; Object.Destroy(collider); }
        g.transform.SetParent(parent,false); g.transform.localPosition = position; g.transform.localScale = scale; g.transform.localRotation = rotation;
        var renderer = g.GetComponent<Renderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
        return g.transform;
    }

    private Mesh CrystalMesh()
    {
        // Flat facets with two offset tips give the crystal an asymmetric gem silhouette.
        var verts=new List<Vector3>(); var tri=new List<int>();
        const int n=6; Vector3 front=new Vector3(0,0,.135f),back=new Vector3(0,0,-.075f);
        for(int i=0;i<n;i++)
        {
            float a=2f*Mathf.PI*i/n,b=2f*Mathf.PI*(i+1)/n;
            Vector3 x=new Vector3(Mathf.Cos(a)*.075f, Mathf.Sin(a)*.075f,0f);
            Vector3 y=new Vector3(Mathf.Cos(b)*.075f, Mathf.Sin(b)*.075f,0f);
            int k=verts.Count; verts.Add(front); verts.Add(x); verts.Add(y); tri.Add(k);tri.Add(k+1);tri.Add(k+2);
            k=verts.Count; verts.Add(back); verts.Add(y); verts.Add(x);tri.Add(k);tri.Add(k+1);tri.Add(k+2);
        }
        var mesh = new Mesh { name="Noor six-facet crystal" }; mesh.SetVertices(verts); mesh.SetTriangles(tri,0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh); return mesh;
    }

    private void MakeRing(Transform parent, Material mat, float radius, float width)
    {
        const int major=32, minor=8;
        var vertices=new Vector3[major*minor];var t=new List<int>(major*minor*6);
        for(int i=0;i<major;i++)for(int j=0;j<minor;j++)
        {
            float a=2f*Mathf.PI*i/major,b=2f*Mathf.PI*j/minor;
            float w=radius+width*Mathf.Cos(b);
            vertices[i*minor+j]=new Vector3(Mathf.Cos(a)*w,Mathf.Sin(a)*w,width*Mathf.Sin(b));
            int k=i*minor+j,m=((i+1)%major)*minor+j,p=i*minor+(j+1)%minor,q=((i+1)%major)*minor+(j+1)%minor;
            t.Add(k);t.Add(m);t.Add(p);t.Add(p);t.Add(m);t.Add(q);
        }
        var mesh=new Mesh { name="Noor rune halo" };mesh.vertices=vertices;mesh.SetTriangles(t,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();meshes.Add(mesh);
        var g=new GameObject("Halo",typeof(MeshFilter),typeof(MeshRenderer));g.transform.SetParent(parent,false);
        g.GetComponent<MeshFilter>().sharedMesh=mesh;var r=g.GetComponent<MeshRenderer>();r.sharedMaterial=mat;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
    }

    private LineRenderer Line(Transform parent,string name,float width,Color color)
    {
        var obj=Group(name,parent);var line=obj.AddComponent<LineRenderer>();
        line.sharedMaterial=pulseMat;line.useWorldSpace=true;line.positionCount=2;line.startWidth=width;line.endWidth=width*.55f;
        line.numCapVertices=6;line.startColor=color;line.endColor=color;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows=false;return line;
    }

    internal void SetHeld(bool value) { if(held && held.activeSelf!=value) held.SetActive(value); }
    internal void Place(Vector3 location,Vector3 direction,float castAge)
    {
        if(!held) return;
        if(direction.sqrMagnitude<.0001f) direction=Vector3.forward;
        Vector3 up=Mathf.Abs(Vector3.Dot(direction.normalized,Vector3.up))>.97f?Vector3.right:Vector3.up;
        held.transform.SetPositionAndRotation(location,Quaternion.LookRotation(direction,up));
        // A little squash and rune spin communicates magical release, not mechanical recoil.
        float wave=castAge<.22f ? Mathf.Sin(Mathf.Clamp01(castAge/.22f)*Mathf.PI):0f;
        held.transform.localScale=new Vector3(1f+wave*.05f,1f+wave*.05f,1f-wave*.12f);
        orbit.localRotation=Quaternion.Euler(0,0,spin);core.localRotation=Quaternion.Euler(0,0,-spin*1.35f);
        core.localPosition=new Vector3(0,.055f,.23f+.012f*Mathf.Sin(spin*Mathf.Deg2Rad*2f));
    }

    internal void Pulse(Vector3 from,Vector3 to,bool contact)
    {
        effectAge=0;burst=contact;endPoint=to;
        effect.SetActive(true);
        aura.SetPosition(0,from);aura.SetPosition(1,to);
        streak.SetPosition(0,from);streak.SetPosition(1,to);
        sparks.gameObject.SetActive(contact);sparks.position=to;impact.localScale=Vector3.one;
        Tick(0);
    }
    internal void Tick(float dt)
    {
        spin=Mathf.Repeat(spin+dt*85f,360f);
        if(!effect.activeSelf) return;
        effectAge+=dt;
        if(effectAge>=.34f){ClearEffect();return;}
        float u=Mathf.Clamp01(effectAge/.34f),fade=1f-u;
        aura.startWidth=.080f*fade; aura.endWidth=.044f*fade;
        streak.startWidth=.032f*fade*fade; streak.endWidth=.018f*fade*fade;
        aura.startColor=new Color(Mint.r,Mint.g,Mint.b,fade*.9f);aura.endColor=new Color(Mint.r,Mint.g,Mint.b,fade*.38f);
        streak.startColor=new Color(Warm.r,Warm.g,Warm.b,fade);streak.endColor=new Color(.9f,1f,1f,fade*.6f);
        if(burst)
        {
            sparks.position=endPoint;impact.localScale=Vector3.one*(1f+u*3f);
            if(Camera.main) impact.rotation=Camera.main.transform.rotation;
            for(int i=0;i<motes.Length;i++)
            {float a=i*2f*Mathf.PI/motes.Length;Transform mote=motes[i];mote.localPosition=new Vector3(Mathf.Cos(a),Mathf.Sin(a),.25f*Mathf.Sin(a*2f))*(.10f+u*.36f);mote.localScale=Vector3.one*(.055f*fade);}
        }
    }
    internal void ClearEffect() { if(effect) effect.SetActive(false); effectAge=1f; }
    internal void Dispose()
    {
        if(root) Object.Destroy(root);
        foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
        foreach(var mat in materials) if(mat) Object.Destroy(mat);
    }
}
