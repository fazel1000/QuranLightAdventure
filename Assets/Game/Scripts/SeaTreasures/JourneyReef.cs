using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Spawn in the active play area. No rigid bodies, NavMesh or changes to the collision matrix.
public sealed partial class JourneyReef : MonoBehaviour
{
    const string Grade = "First Grade of Elementary School";
    [Range(1,40)] public int fishCount=16;
    [Range(1,6)] public int sharkCount=2;
    public static bool RangedAllowed(Scene scene) => !JourneyPlayerSwimming.IsSwimming || scene.name==Grade;
    static readonly List<JourneyReef> reefs=new List<JourneyReef>();
    [Header("Sea ambience and aim")]
    [Range(0f, .45f)] public float seaVolume = .135f;
    [Range(10f, 28f)] public float schoolRadius = 19f;
    [Range(5f, 35f)] public float autoAimRange = 26f;
    public bool underwaterAutoAim = true;
    AudioSource ocean;
    bool audioRequested;
    float gain, effort;
    Vector3 lastSwimPosition;
    bool measuring;
    [Range(1,2)] public float waterBoost=1.38f;
    [Range(0,.6f)] public float swimmingLift=.29f;
    int spawnSequence;

    void MixOcean(bool swimming)
    {
        if(swimming && !audioRequested)
        {
            audioRequested=true;
            var bed=Resources.Load<AudioClip>("JourneySeaBed");
            if(bed)
            {
                ocean=gameObject.AddComponent<AudioSource>();
                ocean.playOnAwake=false;
                ocean.loop=true;
                ocean.spatialBlend=0f;
                ocean.dopplerLevel=0f;
                ocean.volume=0;
                ocean.clip=bed;
            }
            else Debug.LogWarning("Missing Resources/JourneySeaBed.ogg",this);
        }
        if(!ocean)return;
        float level=swimming && seaVolume>0 ? 1f : 0f;
        gain=Mathf.MoveTowards(gain,level,Time.unscaledDeltaTime/(level>gain?1.6f:1.15f));
        float speed=0;
        if(swimming)
        {
            float dt=Time.deltaTime;
            if(measuring && dt>.0001f) speed=Vector3.Distance(lastSwimPosition,Player.position)/dt;
            lastSwimPosition=Player.position;
        }
        measuring=swimming;
        float target=speed>12f?0:Mathf.InverseLerp(.32f,3.1f,speed);
        effort=Mathf.Lerp(effort,target,1-Mathf.Exp(-Time.unscaledDeltaTime*(target>effort?2.4f:1.35f)));
        ocean.volume=Mathf.Clamp01(seaVolume*waterBoost*(1+swimmingLift*effort))*Mathf.SmoothStep(0f,1f,gain);
        if(gain<=0f)
        {
            if(ocean.isPlaying || ocean.timeSamples>0)ocean.Stop();
        }
        else if(!ocean.isPlaying && !AudioListener.pause && swimming)
            ocean.Play();
    }

    static readonly int Motion=Shader.PropertyToID("_Motion");
    readonly List<Animal> group=new List<Animal>();
    readonly Mesh[] shapes=new Mesh[3];
    JourneyPlayerSwimming swimmer;
    JourneyMenuController menu;
    JourneyWaterVolume sea;
    LightBrushPuzzle scores;
    Material skin;
    float nextSpawn;
    int spawnedFish, spawnedSharks;
    Transform Player => swimmer.player.transform;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetReefs() { reefs.Clear(); SceneManager.sceneLoaded-=Loaded; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Listen() { SceneManager.sceneLoaded+=Loaded; }
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.name!=Grade) return;
        foreach(var reef in Object.FindObjectsByType<JourneyReef>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(reef.gameObject.scene==scene) return;
        var root=new GameObject("Journey Reef");
        SceneManager.MoveGameObjectToScene(root,scene);
        root.AddComponent<JourneyReef>();
    }
    void OnEnable(){if(!reefs.Contains(this)) reefs.Add(this);}
    bool inWater;
    bool InWaterNow => swimmer && swimmer.isActiveAndEnabled && swimmer.player &&
        !swimmer.player.IsDead && swimmer.IsSwimmingNow && !JourneyRideSession.IsOccupied;
    void SetWaterState(bool value)
    {
        if(!value) HideWhale();
        if(inWater==value) return;
        inWater=value;
        for(int i=group.Count-1;i>=0;i--)
        {
            var a=group[i];
            if(!a.live || !a.root)
            {
                if(a.root) Destroy(a.root.gameObject);
                group.RemoveAt(i);
                continue;
            }
            a.root.gameObject.SetActive(value);
        }
    }
    void OnDisable()
    {
        FinishStory();
        measuring=false; effort=0;
        if(ocean) ocean.Stop();
        gain=0;
        SetWaterState(false);
        reefs.Remove(this);
    }
    void OnDestroy()
    {
        ReleaseWhale();
        if(skin) Destroy(skin);
        foreach(var mesh in shapes) if(mesh) Destroy(mesh);
    }
    T Local<T>() where T:Component
    {
        foreach(var x in Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(x.gameObject.scene==gameObject.scene) return x;
        return null;
    }
    void Start()
    {
        menu=Local<JourneyMenuController>(); scores=Local<LightBrushPuzzle>();
        foreach(var s in Object.FindObjectsByType<JourneyPlayerSwimming>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(s.gameObject.scene==gameObject.scene && s.player && s.player.IsPlayer) {swimmer=s;break;}
        if(!swimmer || !menu)
        {
            Debug.LogError("Journey Reef needs the player swimmer and menu.",this);
            enabled=false;
        }
    }
    void PrepareVisuals()
    {
        Shader shader=Resources.Load<Shader>("JourneyReefSkin");
        if(!shader || !shader.isSupported)
        {
            Debug.LogError("Journey Reef needs its URP shader, player swimmer and menu.",this);
            enabled=false;return;
        }
        skin=new Material(shader);
        for(int i=0;i<3;i++) shapes[i]=new JourneyReefMesh().Build(i);
    }
    static bool Space(JourneyWaterVolume water,Vector3 p,float r)
    {
        return water && water.ContainsHorizontal(p,r) && p.y+r<water.SurfaceY &&
            water.ContainsWaterAt(p-Vector3.up*r) &&
            !Physics.CheckSphere(p,r,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
    }
    bool Spawn(bool shark)
    {
        float length=shark?Random.Range(2.65f,3.4f):Random.Range(.76f,1.24f);
        float r=length*.57f;
        Vector3 origin=Player.position;
        Vector3 heading=Vector3.ProjectOnPlane(Player.forward,Vector3.up).normalized;
        if(heading.sqrMagnitude<.01f) heading=Vector3.forward;
        for(int j=0;j<8;j++)
        {
            // Distribute successive arrivals around the diver, with irregular gaps and depth.
            float angle=(spawnSequence+j)*137.508f+Random.Range(-27f,27f);
            float outer=shark?schoolRadius+4f:schoolRadius;
            float inner=shark?9f:4.5f;
            float distance=Mathf.Sqrt(Mathf.Lerp(inner*inner,outer*outer,Random.value));
            Vector3 p=origin+Quaternion.Euler(0,angle,0)*heading*distance;
            p.y=Mathf.Min(sea.SurfaceY-r-.45f,origin.y+Random.Range(-6.5f,2.5f));
            if(!Space(sea,p,r)) continue;
            // Reject points buried below the terrain, including inside a closed collider.
            Vector3 top=new Vector3(p.x,sea.SurfaceY+.1f,p.z);
            if(Physics.Linecast(top,p,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
            bool near=false;
            foreach(var a in group) if(a.live && (a.Pos-p).sqrMagnitude<Mathf.Pow(Mathf.Max(2.75f,r+a.length*.68f),2)){near=true;break;}
            if(near || (p-origin).sqrMagnitude<9f)continue;
            int type=shark?2:spawnedFish%2;
            var go=new GameObject(shark?"Reef Shark":type==0?"Turquoise Butterfly":"Amber Butterfly",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(transform,false);
            go.transform.position=p;
            go.transform.localScale=Vector3.one*length;
            go.transform.rotation=Quaternion.LookRotation(Quaternion.Euler(0,Random.Range(-105f,105f),0)*heading);
            go.GetComponent<MeshFilter>().sharedMesh=shapes[type];
            var renderer=go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=skin;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            spawnSequence++;
            group.Add(new Animal(this,renderer,shark,length));
            return true;
        }
        return false;
    }
    void Update()
    {
        bool listen=InWaterNow && menu && menu.IsGameplayActive && Time.timeScale>0f &&
            !JourneyQuranReader.IsOpen && !JourneyVoiceBoard.IsPointerCaptured && !story;
        MixOcean(listen);
        MixSong(listen);
        if(story) return;
        TickCard(listen);
        if(!InWaterNow)
        {
            SetWaterState(false);
            return;
        }
        if(!menu || !menu.IsGameplayActive || Time.timeScale<=0f) return;
        if(!sea || !sea.ContainsHorizontal(Player.position))
            sea=JourneyWaterVolume.FindAt(Player.position,gameObject.scene);
        if(!sea || !sea.IsUsable) { SetWaterState(false); return; }
        if(!skin) PrepareVisuals();
        if(!skin) return;
        SetWaterState(true);
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        TickWhale(listen);
        if(story) return;
        if(Time.time>=nextSpawn && sea.ContainsHorizontal(Player.position) && Player.position.y<sea.SurfaceY+3f)
        {
            nextSpawn=Time.time+.22f;
            if(spawnedFish<fishCount && Spawn(false)) spawnedFish++;
            if(spawnedSharks<sharkCount && Spawn(true)) spawnedSharks++;
            for(int index=group.Count-1;index>=0;index--)
            {
                var a=group[index];
                if(!a.live || (a.Pos-Player.position).sqrMagnitude<=50*50) continue;
                // Recycle a distant living individual only, never a defeated one.
                if(a.shark)spawnedSharks--;else spawnedFish--;
                a.live=false;Destroy(a.root.gameObject);group.RemoveAt(index);break;
            }
        }
        float dt=Mathf.Min(.06f,Time.deltaTime);
        for(int i=group.Count-1;i>=0;i--)
            if(!group[i].Step(dt)) group.RemoveAt(i);
    }
    // Called at weapon release, not while merely moving the reticle.
    internal static Animal LockOn(Scene scene, Camera view, Vector3 start, Vector3 aim, float radius)
    {
        if(!view || !JourneyPlayerSwimming.IsSwimming) return null;
        Animal winner=null;
        float best=float.PositiveInfinity;
        foreach(var reef in reefs)
        {
            if(!reef || reef.gameObject.scene!=scene || !reef.underwaterAutoAim ||
                !reef.inWater || !reef.InWaterNow || !reef.isActiveAndEnabled) continue;
            Vector3 eye=view.transform.position;
            Vector3 facing=(aim-eye).normalized;
            if(facing.sqrMagnitude<.01f)facing=view.transform.forward;
            foreach(var a in reef.group)
            {
                if(!a.Available)continue;
                Vector3 point=a.Pos;
                Vector3 vp=view.WorldToViewportPoint(point);
                if(vp.z<=view.nearClipPlane || vp.x<0 || vp.y<0 || vp.x>1 || vp.y>1)continue;
                float distance=Vector3.Distance(start,point);
                if(distance>reef.autoAimRange || distance<.05f)continue;
                float cost=1f-Vector3.Dot(facing,(point-eye).normalized)+.085f*distance/reef.autoAimRange;
                if(cost>=best || !ClearPath(eye,point,reef.Player) || !ClearPath(start,point,reef.Player)) continue;
                if(radius>0f)
                {
                    bool blocked=false;
                    foreach(var h in Physics.SphereCastAll(start,radius,(point-start)/distance,distance,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        if(!h.transform.IsChildOf(reef.Player)){blocked=true;break;}
                    if(blocked)continue;
                }
                best=cost;
                winner=a;
            }
        }
        return winner;
    }
    internal static bool ClearPath(Vector3 start,Vector3 end,Transform owner)
    {
        Vector3 d=end-start;
        foreach(var h in Physics.RaycastAll(start,d.normalized,d.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if(!h.transform.IsChildOf(owner)) return false;
        return true;
    }
    // Swept projectile vs three body sections. The caller clips the distance at the first solid obstacle.
    internal static Animal Trace(Scene scene,Ray ray,ref float limit,float radius)
    {
        Animal best=null;
        foreach(var reef in reefs)
        {
            if(!reef || reef.gameObject.scene!=scene || !reef.isActiveAndEnabled || !reef.inWater || !reef.InWaterNow) continue;
            foreach(var a in reef.group)
            {
                if(!a.live || !a.root) continue;
                Vector3 center=a.Pos-ray.origin;
                if(center.sqrMagnitude>(limit+a.length)*(limit+a.length)) continue;
                for(int i=-1;i<=1;i++)
                {
                    var rel=center+a.root.forward*((.06f+i*.235f)*a.length);
                    float r=radius+a.length*(a.shark? 0.142f:.184f)*(i==0?1f:.86f);
                    float along=Vector3.Dot(ray.direction,rel);
                    float disc=r*r-rel.sqrMagnitude+along*along;
                    if(disc<0) continue;
                    float half=Mathf.Sqrt(disc);
                    if(along+half<0)continue;
                    float d=Mathf.Max(0,along-half);
                    if(d>=limit)continue;
                    limit=d;best=a;
                }
            }
        }
        return best;
    }
    internal sealed class Animal
    {
        readonly JourneyReef reef;
        readonly Renderer model;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        internal readonly Transform root;
        internal readonly bool shark;
        internal readonly float length;
        internal bool live=true;
        internal Vector3 Pos=>root.position;
        internal bool Available=>live && root && reef && reef.inWater && reef.InWaterNow;
        Vector3 desired;
        float phase,speed,think,bank,death,seed;
        public Animal(JourneyReef owner,Renderer mr,bool big,float size)
        {
            reef=owner;model=mr;root=mr.transform;shark=big;length=size;
            phase=seed=Random.value*6.28f;speed=big?1.7f:1f;
            desired=root.forward;think=Random.value*.16f;
        }
        internal bool Strike()
        {
            if(!live || !root || !reef || !reef.inWater || !reef.InWaterNow) return false;
            live=false;
            if(reef.scores) reef.scores.AddCoins(200);
            else JourneyCoinWallet.Add(200);
            JourneySeaPoints.Show(reef.Player,reef.swimmer.viewCamera,200);
            return true;
        }
        float pace=1;
        void Steer()
        {
            Vector3 p=Pos,f=root.forward,cohesion=Vector3.zero,align=Vector3.zero,avoid=Vector3.zero;
            int count=0;
            foreach(var b in reef.group)
            {
                if(b==this || !b.live)continue;
                Vector3 d=b.Pos-p;float sq=d.sqrMagnitude;
                if(sq>36f)continue;
                if(sq<Mathf.Max(7.84f,Mathf.Pow(.85f*(length+b.length),2)) || (!shark && b.shark && sq<25))
                    avoid-=d/(.14f+sq)*(b.shark?4f:1.6f);
                // Gentle flocking in local pockets, without collapsing into a single swarm.
                if(shark || b.shark || count>=3) continue;
                cohesion+=d;align+=b.root.forward;count++;
            }
            Vector3 toPlayer=reef.Player.position-p;
            float dist=toPlayer.magnitude;
            bool flee=dist<(shark?2.8f:2.4f);
            pace=(shark?1.78f:1.02f)*(.84f+.32f*Mathf.PerlinNoise(seed,Time.time*.45f))*(flee?2.15f:1f);
            float yaw=(Mathf.PerlinNoise(seed,Time.time*.32f)-.5f)*92f;
            Vector3 dir=Quaternion.Euler(0,yaw,0)*f;
            dir.y=.4f*Mathf.Sin(Time.time*.63f+seed);
            if(count>0)dir+=align/count*.48f+cohesion/count*.063f;
            dir+=avoid;
            if(flee) dir-=toPlayer.normalized*3f;
            float roam=reef.schoolRadius*(.79f+.22f*Mathf.Sin(seed))+(shark?4f:0f);
            if(dist>roam)dir+=toPlayer.normalized*Mathf.Min(3f,(dist-roam)*.29f);
            if(!shark && dist<5f)dir-=toPlayer.normalized*(5f-dist)*.36f;
            float r=length*.55f;
            if(p.y>reef.sea.SurfaceY-r-.7f)dir.y-=1.7f;
            float look=r+pace*1.3f;
            if(!Space(reef.sea,p+f*look,r) || Physics.SphereCast(p,r*.8f,f,out _,look,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                float best=float.NegativeInfinity;Vector3 escape=-f;
                for(int i=0;i<10;i++)
                {
                    Vector3 option=Quaternion.Euler(0,(i%2==0?1:-1)*(40f+32f*(i/2)),0)*f;
                    option.y=i%3==0? 0.38f:-.24f;option.Normalize();
                    if(!Space(reef.sea,p+option*look,r))continue;
                    float score=Vector3.Dot(option,dir.normalized)+Vector3.Dot(option,f);
                    if(score>best){best=score;escape=option;}
                }
                dir=escape;
            }
            dir.y=Mathf.Clamp(dir.y,-.46f,.46f);
            desired=dir.sqrMagnitude>.001f?dir.normalized:f;
        }
        internal bool Step(float dt)
        {
            if(!root)return false;
            if(!live)
            {
                death+=dt;
                root.Rotate(0,0,dt*240f);
                root.localScale=Vector3.one*length*(1-Mathf.SmoothStep(0,1,death/.48f));
                if(death>=.48f){Object.Destroy(root.gameObject);return false;}
                return true;
            }
            think-=dt;
            if(think<=0){think=.14f+seed*.013f;Steer();}
            float turn=Vector3.Dot(root.right,desired);
            if(Vector3.Dot(root.forward,desired)<-.96f)
                desired=(desired+.4f*root.right).normalized;
            bank=Mathf.Lerp(bank,-turn*23f,dt*5);
            Vector3 dir=Vector3.RotateTowards(root.forward,desired,dt*(shark?1.04f:2.6f),0);
            dir.y=Mathf.Clamp(dir.y,-.52f,.52f);dir.Normalize();
            root.rotation=Quaternion.LookRotation(dir,Vector3.up)*Quaternion.Euler(0,0,bank);
            speed=Mathf.MoveTowards(speed,pace,dt*2.5f);
            Vector3 next=Pos+dir*(speed*dt);
            if(Space(reef.sea,next,length*.54f))root.position=next;
            else
            {
                speed*=.8f;
                if(think<.05f) think=0;
                desired=Quaternion.AngleAxis(seed>3.14f?105f:-105f,Vector3.up)*dir;
            }
            phase+=dt*(shark?3.6f:5.2f)*(1f+speed/length);
            block.SetVector(Motion,new Vector4(phase,shark? 0.112f:.154f,-turn*.12f,0));
            model.SetPropertyBlock(block);
            return true;
        }
    }
}
