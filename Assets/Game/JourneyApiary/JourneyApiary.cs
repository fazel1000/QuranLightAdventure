using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class JourneyApiary : MonoBehaviour
{
    [Header("Hive | world coordinates at base")]
    public Vector3 hivePosition;
    [Range(-180,180)] public float hiveYaw;
    [Range(.6f,3)] public float hiveScale=1.32f;
    [Range(2,12)] public float interactionDistance=6;
    [Header("Flower search")]
    public Terrain flowerTerrain;
    public int[] flowerLayers=new int[0];
    public Transform[] flowerTips=new Transform[0];
    [Range(4,80)] public float flowerRadius=30;
    [Range(-.5f,1)] public float landingHeightOffset;
    public bool fallbackDaisies=true;
    [Header("Colony")]
    [Range(3,24)] public int beeCount=12;
    [Tooltip("Limit flower trips to this distance even in scenes saved with a large Flower Radius.")]
    [Range(5f,20f)] public float maxBeeRange=8f;
    public float SearchRadius=>Mathf.Min(flowerRadius,maxBeeRange);
    [Range(.22f,1)] public float beeLength=.49f;
    [Range(1,9)] public float flightSpeed=3.8f;
    [Range(20,130)] public float activeDistance=70;
    [Range(0,1)] public float soundVolume=.38f;

    JourneyMenuController menu;

    Transform player,hive;
    Camera view;
    Mesh skep,beeMesh,daisy;
    Material material;
    MeshRenderer basket;
    [Tooltip("Optional override for a camera without the MainCamera tag.")]
    public Camera hiveCamera;
    AudioSource colony,flight,tap;
    Vector3 Door=>hive.TransformPoint(0,.83f,1.32f);
    Vector3 Center=>hive.TransformPoint(0,1,0);
    readonly List<Vector3> flowers=new List<Vector3>();
    Worker[] workers=System.Array.Empty<Worker>();
    MaterialPropertyBlock props;
    static readonly int Params=Shader.PropertyToID("_Bee");
    static T Asset<T>(string id) where T:Object=>Resources.Load<T>("Apiary/"+id);
    static Mesh Model(string key)
    {
        using(var reader=new BinaryReader(new MemoryStream(Asset<TextAsset>(key).bytes)))
        {
            int n=reader.ReadInt32(),count=reader.ReadInt32()*3;
            var points=new Vector3[n];var colors=new Color32[n];var faces=new int[count];
            for(int i=0;i<n;i++)
            {
                points[i]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                Color c=new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                colors[i]=QualitySettings.activeColorSpace==ColorSpace.Linear?c.linear:c;
            }
            for(int i=0;i<count;i++)faces[i]=reader.ReadUInt16();
            var mesh=new Mesh{name=key,vertices=points,colors32=colors,triangles=faces};
            mesh.RecalculateNormals();
            if(key=="Honeybee")mesh.bounds=new Bounds(Vector3.zero,Vector3.one*2);
            return mesh;
        }
    }
    MeshRenderer RenderPart(Mesh mesh)
    {
        var g=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(transform,false);
        g.GetComponent<MeshFilter>().sharedMesh=mesh;
        var r=g.GetComponent<MeshRenderer>();
        r.sharedMaterial=material;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }
    AudioSource Sound(string key,bool loop)
    {
        var a=gameObject.AddComponent<AudioSource>();
        a.playOnAwake=false;a.loop=loop;a.spatialBlend=0;a.volume=0;
        a.priority=loop?68:32;
        a.clip=Asset<AudioClip>(key);
        if(!a.clip)Debug.LogWarning("Missing Resources/Apiary/"+key,this);
        else if(a.clip.loadState==AudioDataLoadState.Unloaded)a.clip.LoadAudioData();
        return a;
    }
    void Awake()
    {
        props=new MaterialPropertyBlock();
        var shader=Asset<Shader>("Meadow");
        if(!shader || !shader.isSupported){Debug.LogError("Apiary requires URP",this);enabled=false;return;}
        material=new Material(shader);
        skep=Model("Skep");
        basket=RenderPart(skep);hive=basket.transform;
        SetHivePose();
        hive.gameObject.layer=2;
        colony=Sound("Colony",true);flight=Sound("Flight",true);tap=Sound("Tap",false);
        tap.volume=soundVolume;
        // Only managed worker records, allocated once. A failed load cannot create objects each frame.
        beeMesh=Model("Honeybee");
        workers=new Worker[Mathf.Clamp(beeCount,3,24)];
        for(int i=0;i<workers.Length;i++)workers[i]=new Worker(this,i);
        ResetFlights();
        BuildHoney();
    }
    Vector3 configuredPosition;
    float configuredYaw,configuredScale;
    void SetHivePose()
    {
        hive.SetPositionAndRotation(hivePosition,Quaternion.Euler(0,hiveYaw,0));
        hive.localScale=Vector3.one*hiveScale;
        configuredPosition=hivePosition;configuredYaw=hiveYaw;configuredScale=hiveScale;
    }
    void Resolve()
    {
        foreach(var s in FindObjectsByType<JourneyPlayerSwimming>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(s.gameObject.scene==gameObject.scene && s.player && s.player.IsPlayer)
            {player=s.player.transform;break;}
        foreach(var x in FindObjectsByType<JourneyMenuController>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(x.gameObject.scene==gameObject.scene && x.isActiveAndEnabled){menu=x;break;}
        if(!player)
            foreach(var actor in FindObjectsByType<GameCreator.Runtime.Characters.Character>(FindObjectsSortMode.None))
                if(actor.gameObject.scene==gameObject.scene && actor.IsPlayer){player=actor.transform;break;}
    }
    public static bool NamedFlower(string id)
    {
        string s=id.ToLowerInvariant();
        foreach(string word in new[]{"flower","daisy","daisies","poppy","lavender","lupin","tulip","blossom","bloom","گل"})
            if(s.Contains(word))return true;
        return false;
    }
    public static string LayerName(DetailPrototype d)=>d.prototype?d.prototype.name:d.prototypeTexture?d.prototypeTexture.name:"";
    bool scanning,ready,showWorkers;
    float gateTime;
    int GateCount=>Mathf.Min(4,workers.Length);
    void ResetFlights()
    {
        gateTime=0;
        foreach(var worker in workers)worker.Reset();
    }

    // Graphics.RenderMesh submits the shared mesh for just this frame.
    // The hive has no bee GameObjects or per-bee Renderer toggles.
    void LateUpdate()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        AnimateHoney();
        if(!showWorkers || !beeMesh || !material || !hive)return;
        float dt=Mathf.Min(.06f,Time.deltaTime);
        gateTime=Mathf.Repeat(gateTime+dt,7.2f);
        foreach(var w in workers)
        {
            w.Tick(dt);
            w.Draw();
        }
    }
    IEnumerator LocateFlowers()
    {
        scanning=true;
        flowers.Clear();
        float radius=SearchRadius;
        foreach(var tip in flowerTips)
            if(tip && (tip.position-hivePosition).sqrMagnitude<=radius*radius)flowers.Add(tip.position);
        if(flowers.Count==0)
        foreach(var terrain in Terrain.activeTerrains)
        {
            if(terrain.gameObject.scene!=gameObject.scene || (flowerTerrain && terrain!=flowerTerrain))continue;
            var data=terrain.terrainData;
            int count=data.detailPatchCount;
            if(count<1 || terrain.detailObjectDensity<=0)continue;
            Vector3 origin=terrain.transform.position,rel=hivePosition-origin;
            float sx=data.size.x/count,sz=data.size.z/count;
            int x0=Mathf.Max(0,Mathf.FloorToInt((rel.x-radius)/sx));
            int x1=Mathf.Min(count-1,Mathf.FloorToInt((rel.x+radius)/sx));
            int z0=Mathf.Max(0,Mathf.FloorToInt((rel.z-radius)/sz));
            int z1=Mathf.Min(count-1,Mathf.FloorToInt((rel.z+radius)/sz));
            var layers=data.detailPrototypes;
            int budget=0;
            for(int layer=0;layer<layers.Length;layer++)
            {
                var d=layers[layer];
                if(flowerLayers.Length>0?System.Array.IndexOf(flowerLayers,layer)<0:!NamedFlower(LayerName(d)))continue;
                float top=.9f;
                if(d.prototype)
                {
                    var mesh=d.prototype.GetComponentInChildren<MeshFilter>();
                    if(mesh && mesh.sharedMesh)top=mesh.sharedMesh.bounds.max.y*mesh.transform.lossyScale.y;
                }
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {
                    if(++budget>5){budget=0;yield return null;}
                    var details=data.ComputeDetailInstanceTransforms(x,z,layer,terrain.detailObjectDensity,out _);
                    int step=Mathf.Max(1,details.Length/64);
                    for(int i=0;i<details.Length;i+=step)
                    {
                        var v=details[i];
                        Vector3 p=origin+new Vector3(v.posX,v.posY+top*v.scaleY+landingHeightOffset,v.posZ);
                        float dist=(p-hivePosition).sqrMagnitude;
                        if(dist>radius*radius || dist<4*hiveScale*hiveScale)continue;
                        if(flowers.Count<512)flowers.Add(p);
                        else flowers[Random.Range(0,512)]=p;
                    }
                }
            }
        }
        if(flowers.Count==0 && fallbackDaisies)
        {
            Debug.LogWarning("No flower details found. Using temporary daisies. Select Flower Layers or assign Flower Tips.",this);
            daisy=Model("Daisy");
            for(int i=0;i<20;i++)
            {
                Vector3 p=hivePosition+Quaternion.Euler(0,i*137.51f,0)*Vector3.forward*Mathf.Lerp(hiveScale+.95f,radius-.35f,(i%6)/5f);
                if(!Physics.Raycast(p+Vector3.up*3,Vector3.down,out var h,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                   h.normal.y<.72f || h.rigidbody || (player && h.transform.IsChildOf(player)))continue;
                if((h.point-hivePosition).sqrMagnitude>radius*radius)continue;
                var f=RenderPart(daisy).transform;
                f.position=h.point;f.localScale=Vector3.one*Random.Range(.8f,1.38f);
                flowers.Add(f.TransformPoint(0,.59f,0));
            }
        }
        if(flowers.Count==0)Debug.LogWarning("Add flower tips or select Terrain flower layers",this);

        ready=true;scanning=false;
    }
    float retry,pulse;
    void Update()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if(!hive)return;
        if((!player || !menu) && Time.unscaledTime>=retry)
        {
            retry=Time.unscaledTime+2;
            Resolve();
        }
        if(hiveCamera && hiveCamera.isActiveAndEnabled)view=hiveCamera;
        else if(!view || !view.isActiveAndEnabled)
        {
            view=Camera.main;
            if(!view)view=FindFirstObjectByType<Camera>();
        }
        // Only actual edits to the three settings invalidate the scan, never transform drift.
        if(configuredPosition!=hivePosition || configuredYaw!=hiveYaw || configuredScale!=hiveScale)
        {
            StopAllCoroutines();
            SetHivePose();
            ResetFlights();
            if(daisy)
            {
                foreach(Transform child in transform)
                    if(child.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh==daisy)Destroy(child.gameObject);
                Destroy(daisy);daisy=null;
            }
            ready=scanning=false;
        }
        Transform listener=player?player:(view?view.transform:null);
        float d=listener?Vector3.Distance(listener.position,Center):float.PositiveInfinity;
        bool gameplay=(!menu || menu.IsGameplayActive) && !JourneyQuranReader.IsOpen;
        float workerRange=JourneyGraphicsSettings.Limit(Mathf.Max(activeDistance,SearchRadius+14),20f);
        showWorkers=d<workerRange;
        float dt=Mathf.Min(.06f,Time.unscaledDeltaTime);

        TickHoney(gameplay);
        // Run the reading first, before audio, terrain sampling or flight rendering.
        if(IsReading)
        {
            if(!gameplay)Close();
            else ReadPage();
        }
        else if(!tasting && gameplay && Time.timeScale>0 && view && (d<=interactionDistance || CanReachJar()))CheckTap();

        float nearest=10,pan=0;
        if(showWorkers)
        foreach(var w in workers)
        {
            if(!w.Flying)continue;
            Vector3 delta=w.position-listener.position;
            if(delta.sqrMagnitude>=nearest*nearest)continue;
            nearest=delta.magnitude;
            if(view)pan=Vector3.Dot(view.transform.right,delta.normalized);
        }
        bool audible=gameplay && (Time.timeScale>0 || IsReading);
        float vol=audible?soundVolume*((IsReading || tasting)? .22f:1f):0;
        Mix(colony,vol*Mathf.SmoothStep(0,1,Mathf.InverseLerp(21,1,d))*.91f);
        Mix(flight,vol*Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,1,nearest))*.68f);
        flight.panStereo=Mathf.Lerp(flight.panStereo,pan*.62f,dt*3);
        if(showWorkers && !ready && !scanning)StartCoroutine(LocateFlowers());
        if(pulse>0)
        {
            pulse=Mathf.Max(0,pulse-dt);
            props.SetVector(Params,new Vector4(0,0,0,1.6f*pulse));
            basket.SetPropertyBlock(props);
            if(glints){glints.SetPropertyBlock(props);glints.enabled=pulse>0;}
        }
    }
    void Mix(AudioSource source,float goal)
    {
        source.volume=Mathf.MoveTowards(source.volume,goal,Time.unscaledDeltaTime*.46f);
        if(goal>0 && source.clip && source.clip.loadState==AudioDataLoadState.Loaded &&
            !source.isPlaying && !AudioListener.pause)source.Play();
        if(source.volume<=0 && source.isPlaying)source.Stop();
    }
    void Silence()
    {
        if(colony){colony.Stop();flight.Stop();tap.Stop();colony.volume=flight.volume=0;}
    }
    void OnDisable()
    {
        FinishHoney();
        if(jar)jar.gameObject.SetActive(false);
        if(spoon)spoon.gameObject.SetActive(false);
        showWorkers=false;
        Silence();Close();
        if(hive)hive.gameObject.SetActive(false);

        if(scanning){StopAllCoroutines();scanning=false;}
    }
    void OnEnable(){if(spoon)spoon.gameObject.SetActive(true);if(jar)jar.gameObject.SetActive(true);if(hive)hive.gameObject.SetActive(true);}
    void OnDestroy()
    {
        ReleaseHoney();
        if(panel)Destroy(panel.gameObject);
        if(material)Destroy(material);
        if(skep)Destroy(skep);
        if(beeMesh)Destroy(beeMesh);
        if(daisy)Destroy(daisy);
        if(motes)Destroy(motes);
    }
    // One flight at a time per worker. Distinct waiting periods keep the entrance free.
    sealed class Worker
    {
        enum State { Inside, Leave, Forage, Land, Rest, Lift, Return, Enter }
        State state;
        readonly JourneyApiary home;
        public Vector3 position;
        Quaternion rotation;
        Vector4 motion;
        readonly float seed,scale;
        readonly int slot;
        bool AtGate=>slot<home.GateCount;
        bool circling;
        bool outside;
        public bool Flying=>(AtGate || circling)?outside:state!=State.Inside && state!=State.Rest;
        Vector3 a,b,c,d,spot,drift;
        float duration,clock;
        int targetIndex=-1;
        public Worker(JourneyApiary h,int index)
        {
            home=h;slot=index;
            seed=Random.Range(0f,30f);scale=h.beeLength*Random.Range(.85f,1.14f);
        }
        public void Reset()
        {
            clock=0;state=State.Inside;targetIndex=-1;circling=outside=false;
            duration=.13f+(slot-home.GateCount)*.32f;
            position=home.hive.TransformPoint(0,.83f,.64f);
            rotation=home.hive.rotation;
            if(AtGate)GateFlight();
        }
        public void Draw()
        {
            if((AtGate || circling)?!outside:state==State.Inside)return;
            home.props.SetVector(Params,motion);
            var rp=new RenderParams(home.material)
            {
                layer=home.hive.gameObject.layer,
                matProps=home.props,
                worldBounds=new Bounds(position,Vector3.one*scale*2.5f),
                shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows=false
            };
            Graphics.RenderMesh(rp,home.beeMesh,0,Matrix4x4.TRS(position,rotation,Vector3.one*scale));
        }

        // Four evenly staggered loops keep at least three workers outside the portal.
        // No flower lookup, arrival timer or random delay can interrupt these flights.
        Vector3 GatePoint(float t)
        {
            float phase=t*2*Mathf.PI;
            float arc=Mathf.Sin(Mathf.PI*t);
            float reach=Mathf.SmoothStep(0,1,Mathf.Clamp01(arc*3f));
            float lane=slot%2==0?1:-1;
            float x=reach*(1.14f*Mathf.Sin(phase)+.15f*lane*arc);
            float y=.83f+reach*(.24f+.64f*arc+.21f*Mathf.Sin(phase+seed));
            float z=.64f+reach*(.92f+.72f*arc+.09f*Mathf.Cos(phase*2+seed));
            return home.hive.TransformPoint(x,y,z);
        }
        void GateFlight()
        {
            float t=Mathf.Repeat(home.gateTime/7.2f+(slot+.5f)/home.GateCount,1);
            outside=t>.049f && t<.951f;
            Vector3 p=GatePoint(t);
            Vector3 tangent=GatePoint(Mathf.Min(1,t+.003f))-GatePoint(Mathf.Max(0,t-.003f));
            if(tangent.sqrMagnitude>.00000001f)
                rotation=Quaternion.LookRotation(tangent)*Quaternion.Euler(0,0,14*Mathf.Sin(t*6.283185f));
            position=p;
            motion=new Vector4(1,seed,t>.64f?1:0,0);
        }
        void Circle()
        {
            circling=outside=true;
            float a=seed+home.gateTime*(2*Mathf.PI/7.2f);
            float r=home.hiveScale+1.2f+.32f*(slot%4);
            position=home.hive.position+new Vector3(r*Mathf.Sin(a),
                home.hiveScale+.32f+.44f*Mathf.Sin(2*a+seed),r*Mathf.Cos(a));
            rotation=Quaternion.Euler(0,a*Mathf.Rad2Deg+90,12);
            motion=new Vector4(1,seed,0,0);
        }
        void Choose()
        {
            int count=home.flowers.Count;
            for(int i=0;i<12;i++)
            {
                int k=Random.Range(0,count);
                bool used=false;
                foreach(var worker in home.workers)
                    if(worker.targetIndex>=0 && (home.flowers[worker.targetIndex]-home.flowers[k]).sqrMagnitude<.49f)
                    {used=true;break;}
                if(!used || i==11){targetIndex=k;break;}
            }
            spot=home.flowers[targetIndex]+Vector3.up*scale*.27f;
            drift=Quaternion.Euler(0,Random.Range(-55f,55f),0)*home.hive.forward;
        }
        void Travel(State next,Vector3 end,float seconds,float rise)
        {
            state=next;clock=0;duration=seconds;
            a=position;d=end;
            Vector3 up=Vector3.up*rise;
            Vector3 lateral=Vector3.Cross(Vector3.up,d-a).normalized*Random.Range(-1.22f,1.22f)*rise;
            b=Vector3.Lerp(a,d,.31f)+up+lateral;
            c=Vector3.Lerp(a,d,.74f)+up-lateral*.54f;
            if(rise>0)
            {
                // Raise long routes over intermediate hills and static obstructions.
                float extra=0;
                for(int i=1;i<=6;i++)
                {
                    float t=i/7f;
                    var p=Curve(t);
                    if(Physics.Raycast(p+Vector3.up*8,Vector3.down,out var hit,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                        && !hit.rigidbody && (!home.player || !hit.transform.IsChildOf(home.player)))
                        extra=Mathf.Max(extra,(hit.point.y+.58f-p.y)/(3*t*(1-t)));
                }
                // Avoid sending workers above tall tree canopies.
                extra=Mathf.Min(extra,1.6f);
                b.y+=extra;c.y+=extra;
                duration=Mathf.Max(1.1f,(Vector3.Distance(a,b)+Vector3.Distance(b,c)+Vector3.Distance(c,d))*.83f/home.flightSpeed);
            }
        }
        Vector3 Curve(float t)
        {
            float q=1-t;
            return a*(q*q*q)+b*(3*q*q*t)+c*(3*q*t*t)+d*(t*t*t);
        }
        void Next()
        {
            clock=0;
            Vector3 entry=home.Door;
            switch(state)
            {
                case State.Inside:
                    Choose();
                    position=home.hive.TransformPoint(0,.83f,.99f);rotation=home.hive.rotation;
                    Travel(State.Leave,entry+drift*.94f+Vector3.up*.37f,.68f,0);break;
                case State.Leave:
                    Travel(State.Forage,spot+Vector3.up*.64f,1,Random.Range(.68f,1.74f));break;
                case State.Forage:Travel(State.Land,spot,.84f,0);break;
                case State.Land:state=State.Rest;duration=Random.Range(2.6f,5.9f);break;
                case State.Rest:targetIndex=-1;Travel(State.Lift,spot+Vector3.up*.83f+drift*.21f,.71f,0);break;
                case State.Lift:Travel(State.Return,entry+drift*.98f,1,Random.Range(.78f,1.94f));break;
                case State.Return:Travel(State.Enter,home.hive.TransformPoint(0,.83f,.96f),.86f,0);break;
                case State.Enter:
                    state=State.Inside;
                    position=home.hive.TransformPoint(0,.83f,.64f);
                    duration=Random.Range(.65f,1.85f);break;
            }
        }
        public void Tick(float dt)
        {
            if(AtGate){GateFlight();return;}
            if(!home.ready){Circle();return;}
            if(circling && home.flowers.Count>0)Reset();
            if(home.flowers.Count==0){Circle();return;}
            clock+=dt;
            if(clock>=duration)
            {
                if(Flying)position=d;
                Next();
            }
            if(state==State.Inside)return;
            float t=Mathf.Clamp01(clock/duration);
            float flap=1;
            if(state==State.Rest)
            {
                flap=.035f;
                position=spot+Vector3.up*(.006f*Mathf.Sin(clock*7+seed));
                rotation=Quaternion.Euler(12+5*Mathf.Sin(clock*6),rotation.eulerAngles.y,0);
            }
            else
            {
                float u=t*t*(3-2*t);
                Vector3 p=Curve(u);
                if(state==State.Forage || state==State.Return)
                    p+=new Vector3(Mathf.Sin(seed+clock*4),Mathf.Sin(clock*5+seed),Mathf.Cos(clock*4))*(.117f*Mathf.Sin(t*Mathf.PI));
                if(state==State.Land)flap=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1,t));
                Vector3 delta=p-position;
                if(delta.sqrMagnitude>1e-8f && delta.x*delta.x+delta.z*delta.z>1e-9f)
                {
                    delta.y=Mathf.Clamp(delta.y,-delta.magnitude*.52f,delta.magnitude*.52f);
                    Quaternion q=Quaternion.LookRotation(delta)*Quaternion.Euler(0,0,10*Mathf.Sin(seed+clock*4));
                    rotation=Quaternion.Slerp(rotation,q,1-Mathf.Exp(-dt*7));
                }
                position=p;
            }
            bool pollen=state==State.Lift || state==State.Return || state==State.Enter || (state==State.Rest && t>.6f);
            motion=new Vector4(flap,seed,pollen?1:0,0);
        }
    }
}
