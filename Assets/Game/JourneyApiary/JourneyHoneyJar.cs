using UnityEngine;
using UnityEngine.UI;
using Character = GameCreator.Runtime.Characters.Character;

public sealed partial class JourneyApiary
{
    [Header("Honey jar | base in world coordinates")]
    public bool useCustomHoneyPosition;
    public Vector3 honeyJarPosition;
    [Range(.85f,1.8f)] public float honeyJarScale=1.32f;
    [Range(-180,180)] public float honeyJarYaw;
    [Range(2,12)] public float honeyTapRange=7;
    [Range(1,4)] public float honeyWalkSpeed=2.15f;
    [Header("Honey tasting | optional spoken lines")]
    public AudioClip bahBahVoice, alhamdulillahVoice;
    [Range(0,1)] public float honeyVolume=.84f;
    Transform jar,spoon;
    Mesh glassShape,goldShape,spoonShape;
    Material glass;
    AudioSource bite;
    AudioClip spoonTap,swallow;
    Canvas speech;
    RawImage words;
    Character eater;
    bool tasting,walking,wasControllable;
    float elapsedHoney,walkPhase,walkLimit,repeatAt;
    int cue;
    Vector3 destinationHoney,previousJar,oldAnchor;
    bool oldManual;
    float oldYaw;
    Vector3 JarCenter=>jar.TransformPoint(0,.43f,0);
    HoneyPose poseHoney;

    public Vector3 DefaultHoneyPosition()
    {
        Vector3 p=hivePosition+Quaternion.Euler(0,hiveYaw,0)*Vector3.right*3;
        float best=999;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*3,Vector3.down,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if(hit.rigidbody || hit.normal.y<.62f || hit.collider is CharacterController ||
                (player && hit.transform.IsChildOf(player)))continue;
            float cost=Mathf.Abs(hit.point.y-hivePosition.y)+(hit.collider is TerrainCollider?0:3);
            if(cost<best){best=cost;p.y=hit.point.y;}
        }
        return p;
    }
    void PlaceJar()
    {
        oldManual=useCustomHoneyPosition;previousJar=honeyJarPosition;oldAnchor=hivePosition;oldYaw=hiveYaw;
        jar.position=oldManual?honeyJarPosition:DefaultHoneyPosition();
    }
    void RestSpoon()
    {
        spoon.SetPositionAndRotation(jar.TransformPoint(.215f,1.0667f,-.08f),
            Quaternion.LookRotation(jar.TransformDirection(-.4f,-.91f,.13f)));
        spoon.localScale=Vector3.one*(1.36f*honeyJarScale);
    }
    void BuildHoney()
    {
        var shader=Asset<Shader>("HoneyGlass");
        if(!shader || !shader.isSupported){Debug.LogWarning("Check the HoneyGlass shader.",this);return;}
        glass=new Material(shader);
        glassShape=Model("JarGlass");goldShape=Model("JarGold");spoonShape=Model("HoneyDipper");
        jar=RenderPart(goldShape).transform;
        var shell=RenderPart(glassShape);
        shell.sharedMaterial=glass;shell.transform.SetParent(jar,false);
        spoon=RenderPart(spoonShape).transform;
        PlaceJar();ArrangeJar();
        bite=gameObject.AddComponent<AudioSource>();
        bite.priority=16;bite.playOnAwake=false;bite.spatialBlend=0;
        spoonTap=Asset<AudioClip>("GlassTap");swallow=Asset<AudioClip>("Taste");
    }
    void ArrangeJar()
    {
        if(oldManual!=useCustomHoneyPosition || previousJar!=honeyJarPosition || oldAnchor!=hivePosition || oldYaw!=hiveYaw)PlaceJar();
        jar.rotation=Quaternion.Euler(0,hiveYaw+honeyJarYaw,0);
        jar.localScale=Vector3.one*honeyJarScale;
        if(!tasting || walking)RestSpoon();
    }
    bool CanReachJar()=>jar && player && Vector3.Distance(player.position,JarCenter)<=honeyTapRange;
    bool JarHit(Ray ray)
    {
        if(!CanReachJar())return false;
        Vector3 local=jar.InverseTransformPoint(ray.origin);
        Vector3 dir=jar.InverseTransformVector(ray.direction).normalized;
        return new Bounds(Vector3.up*.5f,new Vector3(.85f,1.1f,.85f)).IntersectRay(new Ray(local,dir));
    }

    bool FloorAt(Vector3 sample,out Vector3 feet)
    {
        feet=sample;
        if(!Physics.Raycast(sample+Vector3.up*.56f,Vector3.down,out var hit,1.3f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return false;
        if(hit.normal.y<.65f || hit.rigidbody || hit.transform.IsChildOf(player))return false;
        feet=hit.point+Vector3.up*.02f;
        return true;
    }
    readonly RaycastHit[] walkHits=new RaycastHit[16];
    bool ClearStep(Vector3 a,Vector3 b)
    {
        Vector3 delta=b-a;
        if(delta.sqrMagnitude<.000001f)return true;
        int n=Physics.CapsuleCastNonAlloc(a+Vector3.up*.38f,a+Vector3.up*1.18f,.21f,
            delta.normalized,walkHits,delta.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(n==walkHits.Length)return false;
        for(int i=0;i<n;i++)if(!walkHits[i].transform.IsChildOf(player))return false;
        return true;
    }
    static Vector3 FlatHoney(Vector3 delta)=>Vector3.ProjectOnPlane(delta,Vector3.up);
    void BeginHoney()
    {
        if(tasting || IsReading || Time.time<repeatAt || JourneyRideSession.IsOccupied ||
           JourneyPlayerSwimming.IsSwimming || !player)return;
        eater=player.GetComponent<Character>();
        if(!eater || eater.IsDead || !eater.Player.IsControllable || eater.Driver==null || !eater.Driver.IsGrounded)return;
        Vector3 feet=eater.Feet;
        Vector3 approach=FlatHoney(feet-jar.position);
        if(approach.sqrMagnitude<.001f)approach=jar.forward;
        float reach=.405f*honeyJarScale+.33f;
        destinationHoney=jar.position+approach.normalized*reach;
        // Approach only across clear ground. Never move through the hive or other solid scenery.
        if(Vector3.Distance(feet,destinationHoney)>honeyTapRange+1)return;
        walkLimit=2+Vector3.Distance(feet,destinationHoney)/Mathf.Max(.5f,honeyWalkSpeed);
        wasControllable=eater.Player.IsControllable;
        tasting=walking=true;cue=0;
        walkPhase=elapsedHoney=0;
        try
        {
            eater.Player.IsControllable=false;
            eater.Motion.StopToDirection(1);
            poseHoney=new HoneyPose(eater.Animim.Animator);
        }
        catch{FinishHoney();throw;}
    }
    void TickHoney(bool gameplay)
    {
        if(!jar)return;
        if(!tasting){ArrangeJar();return;}
        if(!gameplay || !eater || !eater.isActiveAndEnabled || eater.IsDead || JourneyRideSession.IsOccupied ||
           JourneyPlayerSwimming.IsSwimming || IsReading || Time.timeScale<=0)
        {FinishHoney();return;}
        try
        {
            float dt=Mathf.Min(Time.deltaTime,.065f);
            Vector3 feet=eater.Feet;
            Vector3 delta=FlatHoney(destinationHoney-feet);
            Vector3 face=FlatHoney(jar.position-feet);
            if(face.sqrMagnitude>.0001f)
                eater.Driver.SetRotation(Quaternion.RotateTowards(player.rotation,Quaternion.LookRotation(face),540*dt));
            if(walking)
            {
                walkLimit-=dt;
                if(walkLimit<0){FinishHoney();return;}
                if(delta.magnitude>.055f)
                {
                    Vector3 step=Vector3.ClampMagnitude(delta,honeyWalkSpeed*dt);
                    if(!FloorAt(feet+step,out var next) || Mathf.Abs(next.y-feet.y)>.29f ||
                       !ClearStep(feet,next) || FlatHoney(next-hive.position).magnitude<hiveScale+.19f)
                    {FinishHoney();return;}
                    walkPhase+=step.magnitude*5.8f;
                    eater.Driver.SetPosition(next);
                    eater.Driver.ResetVerticalVelocity();
                    return;
                }
                if(face.sqrMagnitude>.0001f && Vector3.Angle(player.forward,face)>9)return;
                if(Mathf.Abs(jar.position.y-feet.y)>.6f || !ClearStep(feet,feet+face*.74f))
                {FinishHoney();return;}
                walking=false;
            }
            elapsedHoney+=dt;
            float t=elapsedHoney;
            if(cue==0 && t>=.66f){PlayTaste(spoonTap);cue++;}
            if(cue==1 && t>=1.62f){PlayTaste(swallow);cue++;}
            if(cue==2 && t>=2.62f){PlayTaste(bahBahVoice);SayHoney("Yum");cue++;}
            float praise=2.62f+Mathf.Max(1.25f,bahBahVoice?bahBahVoice.length+.24f:0);
            if(cue==3 && t>=praise){PlayTaste(alhamdulillahVoice);SayHoney("Praise");cue++;}
            if(t>=praise+Mathf.Max(1.85f,alhamdulillahVoice?alhamdulillahVoice.length+.35f:0))FinishHoney();
        }
        catch{FinishHoney();throw;}
    }
    void PlayTaste(AudioClip clip)
    {
        if(clip)bite.PlayOneShot(clip,honeyVolume);
    }
    void SayHoney(string id)
    {
        if(!speech)
        {
            var go=new GameObject("Honey thanks",typeof(RectTransform),typeof(Canvas));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,gameObject.scene);
            speech=go.GetComponent<Canvas>();speech.renderMode=RenderMode.ScreenSpaceOverlay;speech.sortingOrder=31100;
            words=UI<RawImage>(go.transform,"Speech");
            words.raycastTarget=false;
        }
        words.texture=Asset<Texture2D>(id);
        speech.gameObject.SetActive(true);
    }
    void AnimateHoney()
    {
        if(!tasting || !eater || poseHoney==null)return;
        try
        {
            poseHoney.Apply(this);
            if(speech && speech.gameObject.activeSelf && view)
            {
                Rect area=Screen.safeArea;
                Vector3 s=view.WorldToScreenPoint(poseHoney.HeadPoint(eater.Feet)+Vector3.up*.26f);
                float w=Mathf.Min(area.width*.46f,area.height*.36f),h=w*240/620;
                words.rectTransform.sizeDelta=new Vector2(w,h);
                words.rectTransform.position=new Vector3(Mathf.Clamp(s.x,area.xMin+w*.5f,area.xMax-w*.5f),
                    Mathf.Clamp(s.y+h*.5f,area.yMin+h*.5f,area.yMax-h*.5f),0);
                words.enabled=s.z>0;
            }
        }
        catch{FinishHoney();throw;}
    }
    void FinishHoney()
    {
        if(!tasting)return;
        tasting=walking=false;repeatAt=Time.time+.4f;
        if(eater)eater.Player.IsControllable=wasControllable;
        if(poseHoney!=null)poseHoney.Restore();
        poseHoney=null;
        if(bite)bite.Stop();
        if(speech)speech.gameObject.SetActive(false);
        if(spoon && jar)RestSpoon();
    }
    void ReleaseHoney()
    {
        FinishHoney();
        if(speech)Destroy(speech.gameObject);
        if(jar)Destroy(jar.gameObject);
        if(spoon)Destroy(spoon.gameObject);
        if(glassShape)Destroy(glassShape);
        if(goldShape)Destroy(goldShape);
        if(spoonShape)Destroy(spoonShape);
        if(glass)Destroy(glass);
    }
}
