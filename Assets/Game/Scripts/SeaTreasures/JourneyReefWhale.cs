using UnityEngine;
using UnityEngine.UI;

public sealed partial class JourneyReef
{
    [Header("Whale encounter")]
    public Transform whaleShorePoint;
    [Range(.2f,1.2f)] public float whaleSpeed=.58f;
    [Range(1.2f,3f)] public float mouthDistance=2.25f;
    [Range(0,.65f)] public float whaleVolume=.38f;
    [Tooltip("While checked, ignore the 30-minute wait. Uncheck to resume the remaining time since the last wake-up.")]
    [SerializeField] private bool ignoreWhaleCooldown;
    [Range(3f,12f)] public float mouthApproachRange=8.5f;
    [Range(1f,5f)] public float mouthApproachSpeed=3.4f;
    float approach;
    Transform whale, mandible;
    Mesh bodyMesh, jawMesh;
    MeshRenderer bodyRenderer;
    MaterialPropertyBlock wave;
    AudioSource song;
    float phase, nextTry, nextTurn, open, cooldown, blocked;
    Vector3 heading;
    const float WhaleScale=4f;
    const float Length=11f*WhaleScale;
    const float DiveDepth=6.55f;
    const float PullDistance=1.32f*WhaleScale;
    Vector3 Lip => whale.position+whale.forward*(.485f*Length)-Vector3.up*1.1f;

    const string ReturnKey="Journey.FirstGrade.Whale.ReturnUtc.v1";
    long returnTicks;
    bool readReturn;
    bool Resting()
    {
        if(!readReturn)
        {
            long.TryParse(PlayerPrefs.GetString(ReturnKey,""),out returnTicks);
            readReturn=true;
        }
        if(returnTicks<=0)return false;
        long now=System.DateTime.UtcNow.Ticks;
        long left=returnTicks-now;
        if(left>0 && left<=30L*System.TimeSpan.TicksPerMinute)return true;
        // Expired or invalid timestamp (including a backwards clock change).
        returnTicks=0;
        PlayerPrefs.DeleteKey(ReturnKey);
        return false;
    }

    void StartWhaleRest()
    {
        HideWhale();
        returnTicks=System.DateTime.UtcNow.AddMinutes(30).Ticks;
        readReturn=true;
        PlayerPrefs.SetString(ReturnKey,returnTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }
    readonly Collider[] contacts=new Collider[12];

    Transform Part(Mesh mesh,Transform parent)
    {
        var g=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(parent,false);
        g.GetComponent<MeshFilter>().sharedMesh=mesh;
        var r=g.GetComponent<MeshRenderer>();
        r.sharedMaterial=skin;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }

    void CreateWhale()
    {
        bodyMesh=new JourneyReefMesh().Whale(false);
        jawMesh=new JourneyReefMesh().Whale(true);
        whale=Part(bodyMesh,transform);
        whale.localScale=Vector3.one*Length;
        bodyRenderer=whale.GetComponent<MeshRenderer>();
        mandible=Part(jawMesh,whale);
        mandible.localPosition=Vector3.forward*.17f;
        wave=new MaterialPropertyBlock();
        song=whale.gameObject.AddComponent<AudioSource>();
        song.playOnAwake=false;
        song.loop=true;
        song.spatialBlend=0;
        song.volume=0;
        song.clip=Resources.Load<AudioClip>("JourneyWhaleSong");
    }

    void MixSong(bool listen)
    {
        if(!song || !song.isActiveAndEnabled || !song.clip)return;
        // Measure from the body axis so the call is audible even at the distant tip of the nose.
        float d=50;
        if(listen)
        {
            float along=Mathf.Clamp(Vector3.Dot(Player.position-whale.position,whale.forward),-17f,19f);
            d=Vector3.Distance(Player.position,whale.position+along*whale.forward);
        }
        float proximity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(5,40,d));
        float target=whaleVolume*proximity*proximity;
        song.volume=Mathf.MoveTowards(song.volume,target,Time.unscaledDeltaTime*.32f);
        if(target>0 && !song.isPlaying && !AudioListener.pause)song.Play();
        if(song.volume<=0 && song.isPlaying)song.Stop();
    }

    void HideWhale()
    {
        if(whale && whale.gameObject.activeSelf)
        {
            song.Stop(); song.volume=0;
            whale.gameObject.SetActive(false);
        }
    }
    void ReleaseWhale()
    {
        RemoveVine();
        if(whale) Destroy(whale.gameObject);
        if(bodyMesh)Destroy(bodyMesh);
        if(jawMesh)Destroy(jawMesh);
        if(overlay)Destroy(overlay.gameObject);
    }

    bool Passage(Vector3 center,Vector3 dir)
    {
        Vector3 a=center-dir*(4.45f*WhaleScale),b=center+dir*(4.25f*WhaleScale);
        const float radius=1.45f*WhaleScale;
        if(!sea.ContainsHorizontal(a,radius) || !sea.ContainsHorizontal(b,radius) ||
           center.y>sea.SurfaceY-radius || !sea.ContainsWaterAt(a-Vector3.up*radius) ||
           !sea.ContainsWaterAt(b-Vector3.up*radius))return false;
        int count=Physics.OverlapCapsuleNonAlloc(a,b,radius,contacts,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==contacts.Length)return false;
        for(int i=0;i<count;i++)if(!contacts[i].transform.IsChildOf(Player))return false;
        return true;
    }

    void PlaceWhale()
    {
        nextTry=Time.time+1.8f;
        Vector3 front=Vector3.ProjectOnPlane(Player.forward,Vector3.up).normalized;
        if(front.sqrMagnitude<.1f)front=Vector3.forward;
        for(int i=0;i<12;i++)
        {
            Vector3 radial=Quaternion.AngleAxis(i*137.5f+Random.Range(-18f,18f),Vector3.up)*front;
            Vector3 pos=Player.position+radial*Random.Range(32f,45f);
            pos.y=Mathf.Min(sea.SurfaceY-DiveDepth,Player.position.y+1.1f);
            Vector3 dir=Quaternion.AngleAxis(i%2==0?17:-17,Vector3.up)*-radial;
            if(!Passage(pos,dir) || !ClearPath(Player.position,pos,Player))continue;
            if(!whale)CreateWhale();
            whale.SetPositionAndRotation(pos,Quaternion.LookRotation(dir));
            mandible.localRotation=Quaternion.identity;
            heading=dir; approach=open=blocked=0;nextTurn=Time.time+7;
            whale.gameObject.SetActive(true);
            return;
        }
    }

    void TickWhale(bool listen)
    {
        if(!ignoreWhaleCooldown && Resting()){HideWhale();return;}
        if(!whale || !whale.gameObject.activeSelf)
        {
            if(listen && Time.time>=nextTry && Time.time>=cooldown)PlaceWhale();
            return;
        }
        float d=Vector3.Distance(Player.position,whale.position);
        if(d>80 || !sea.ContainsHorizontal(whale.position) || blocked>5)
        {HideWhale(); nextTry=Time.time+2; return;}
        float dt=Time.deltaTime;
        phase+=dt*.68f;
        if(Time.time>=nextTurn)
        {
            Vector3 line=Vector3.ProjectOnPlane(Player.position-whale.position,Vector3.up).normalized;
            heading=Quaternion.AngleAxis(d>31?18:Random.Range(-35,36),Vector3.up)*(d>31?line:whale.forward);
            nextTurn=Time.time+6;
        }
        Vector3 delta=Player.position-Lip;
        float ahead=Vector3.Dot(delta,whale.forward);
        bool seek=listen && ahead> -1.2f && delta.sqrMagnitude<mouthApproachRange*mouthApproachRange &&
            Time.time>=cooldown && swimmer.player.Player.IsControllable &&
            ClearPath(Player.position,Lip,Player);
        approach=Mathf.MoveTowards(approach,seek?1:0,dt*1.85f);
        Vector3 aim=Vector3.ProjectOnPlane(heading,Vector3.up).normalized;
        if(seek)
        {
            // Aim from the body pivot. A turn at the centre sweeps the lip through a wide arc.
            Vector3 sight=Player.position+Vector3.up*1.1f-whale.position;
            Vector3 flat=Vector3.ProjectOnPlane(sight,Vector3.up);
            float slope=Mathf.Clamp(sight.y/Mathf.Max(1,flat.magnitude),-.27f,.30f);
            aim=(flat.normalized+Vector3.up*slope).normalized;
            nextTurn=Time.time+2;
        }
        Vector3 dir=Vector3.RotateTowards(whale.forward,aim,Mathf.Lerp(.045f,.21f,approach)*dt,0).normalized;
        float depth=Mathf.Min(sea.SurfaceY-DiveDepth,Player.position.y+1.1f)+.16f*Mathf.Sin(phase*.6f);
        float stride=seek?Mathf.Lerp(whaleSpeed,mouthApproachSpeed,approach)*Mathf.InverseLerp(.1f,2.4f,ahead):whaleSpeed;
        Vector3 p=whale.position+Vector3.ProjectOnPlane(dir,Vector3.up).normalized*(stride*dt);
        p.y=Mathf.MoveTowards(p.y,depth,(seek?1.25f:.18f)*dt);
        if(Passage(p,dir)){whale.SetPositionAndRotation(p,Quaternion.LookRotation(dir));blocked=0;}
        else
        {
            if(blocked==0){heading=whale.right;nextTurn=Time.time+9;}
            blocked+=dt;
            Vector3 away=whale.position-whale.forward*(dt*.42f);
            if(Passage(away,whale.forward))whale.position=away;
        }
        wave.SetVector(Motion,new Vector4(phase,.105f,0,1));
        bodyRenderer.SetPropertyBlock(wave);
        Vector3 offset=Player.position-Lip;
        bool front=Vector3.Dot(offset,whale.forward)>-1.2f;
        open=Mathf.MoveTowards(open,seek?1f:(front?Mathf.InverseLerp(9,2.6f,offset.magnitude):0),dt*1.4f);
        mandible.localRotation=Quaternion.Euler(24*open,0,0);
        if(listen && front && open>.45f && offset.sqrMagnitude<mouthDistance*mouthDistance &&
           Mathf.Abs(Vector3.Dot(offset,whale.right))<1.36f && Time.time>=cooldown &&
           swimmer.player.Player.IsControllable && ClearPath(Player.position,Lip-whale.forward*PullDistance,Player)) BeginStory();
    }

    Canvas overlay;
    Image curtain;
    RawImage panel;
    string shown;
    float remaining;
    void EnsureCanvas()
    {
        if(overlay)return;
        var go=new GameObject("Sea verses",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        go.transform.SetParent(transform,false);
        overlay=go.GetComponent<Canvas>();
        overlay.renderMode=RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder=32760;
        curtain=new GameObject("Fade",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        curtain.transform.SetParent(go.transform,false);
        var r=curtain.rectTransform;
        r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
        curtain.color=Color.clear;curtain.raycastTarget=false;
        panel=new GameObject("Ayah",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
        panel.transform.SetParent(go.transform,false);
        panel.raycastTarget=false;
    }
    void ShowCard(string id,float alpha,float height=.5f)
    {
        EnsureCanvas();
        overlay.gameObject.SetActive(true);
        if(shown!=id)
        {
            shown=id;
            panel.texture=id==null?null:Resources.Load<Texture2D>("JourneyAyah"+id);
        }
        panel.enabled=panel.texture && alpha>0;
        if(!panel.enabled)return;
        Rect safe=Screen.safeArea;
        float ratio=(float)panel.texture.width/panel.texture.height;
        float width=Mathf.Min(safe.width*.93f,safe.height*1.26f);
        panel.rectTransform.sizeDelta=new Vector2(width,width/ratio);
        panel.rectTransform.position=new Vector3(safe.center.x,safe.y+safe.height*height,0);
        panel.color=new Color(1,1,1,Mathf.Clamp01(alpha));
    }
    static bool PearlName(string id)
    {
        if(string.IsNullOrEmpty(id))return false;
        string n=id.ToLowerInvariant();
        return n.Contains("pearl") || n.Contains("shell") || n.Contains("oyster") ||
            n.Contains("scallop") || n.Contains("clam") || n.Contains("مروارید") || n.Contains("صدف");
    }
    internal static void PearlReward(JourneySeaTreasure gem)
    {
        if(!PearlName(gem.name) && !PearlName(gem.CollectibleId))
        {
            bool match=false;
            foreach(var f in gem.GetComponentsInChildren<MeshFilter>(true))
                if(PearlName(f.name) || (f.sharedMesh && PearlName(f.sharedMesh.name))) {match=true;break;}
            if(!match)return;
        }
        foreach(var reef in reefs)
            if(reef && !reef.story && reef.gameObject.scene==gem.gameObject.scene)
                reef.remaining=reef.remaining>0?4.65f:5;
    }
    void TickCard(bool listen)
    {
        if(remaining<=0)return;
        remaining=InWaterNow?Mathf.Max(0,remaining-Time.deltaTime):0;
        if(remaining<=0 || !listen){if(overlay)overlay.gameObject.SetActive(false);return;}
        ShowCard("Pearl",Mathf.Min((5-remaining)*3,remaining*2),.75f);
    }
}
