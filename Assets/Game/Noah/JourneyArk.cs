using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using TMPro;
using System;

[DisallowMultipleComponent, DefaultExecutionOrder(1580)]
public sealed class JourneyArk : MonoBehaviour
{
    [Serializable] public sealed class Actor
    {
        public Transform root;
        public Transform[] joints;
        public SkinnedMeshRenderer body;
    }
    public Actor[] people;
    public GameObject near,far,actors;
    public Transform lift,ropes,banner,bundle,chips,crank;
    public Button template;
    public JourneyPlayerCombat combat;
    [Range(0,100)] public int reward = 12;
    [Min(0)] public int siteId;
    [Tooltip("Optional short hammer sound. Plays only on a successful hit.")]
    public AudioClip knock;
    const float EndHeight=8.56f;
    string saveKey;
    int stage, hits, lifted, lastText=-1, previousLanguage=-1;
    float sim,walk,walkBlend,path,animationDue,checkDue,lookupDue,attempt,flash,hoistHeight;
    bool closeEnough,active,quiz,wrong,showResult;
    Transform player;
    Camera view;
    Vector3 guideStart;
    AudioSource audioSource;
    AudioClip madeKnock;
    float finishedUntil;
    // One small, deterministic wood impact. Reuse the clip on every hit.
    void Impact(float pitch)
    {
        if(!audioSource)
        {
            audioSource=gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake=false;audioSource.spatialBlend=0;audioSource.volume=.32f;
        }
        if(!knock && !madeKnock)
        {
            var samples=new float[4410];
            var random=new System.Random(71);
            float noise=0;
            for(int i=0;i<samples.Length;i++)
            {
                float t=i/22050f;
                noise=.6f*noise+.4f*((float)random.NextDouble()*2-1);
                samples[i]=noise*Mathf.Exp(-87*t)+(.36f*Mathf.Sin(1648*t)+.21f*Mathf.Sin(3713*t))*Mathf.Exp(-31*t);
            }
            madeKnock=AudioClip.Create("Wood tap",samples.Length,1,22050,false);
            madeKnock.SetData(samples,0);
        }
        audioSource.pitch=pitch;
        audioSource.PlayOneShot(knock?knock:madeKnock);
    }

    void Start()
    {
        if (!template || people==null || people.Length!=8 || !near || !far)
        {Debug.LogError("Rebuild this shipyard with Tools/Journey/Noah.",this);enabled=false;return;}
        guideStart=people[7].root.localPosition;
        saveKey="Journey.Noah.Yard.v1."+siteId;
        int saved=PlayerPrefs.GetInt(saveKey,0);
        stage=Mathf.Clamp(saved/10,0,5);
        if(stage==2)hits=Mathf.Clamp(saved%10,0,2);
        if(stage==3)lifted=Mathf.Clamp(saved%10,0,2);
        hoistHeight=Height;
        SetLift();
        banner.gameObject.SetActive(stage==5);
        if(knock)
        {
            audioSource=gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake=false;audioSource.spatialBlend=0;audioSource.volume=.32f;
        }
        near.SetActive(false);far.SetActive(false);
    }

    float Height => stage>=4 ? EndHeight : Mathf.Lerp(5,EndHeight,lifted/3f);
    void SetLift()
    {
        crank.localRotation=X((hoistHeight-5)*300);
        lift.localPosition=new Vector3(0,hoistHeight,-7.45f);
        ropes.localPosition=lift.localPosition+Vector3.up*.93f;
        ropes.localScale=new Vector3(1,11.8f-hoistHeight-.93f,1);
    }
    void Save()
    {
        PlayerPrefs.SetInt(saveKey,stage*10+(stage==2?hits:stage==3?lifted:0));
        PlayerPrefs.Save();
    }
    static void Active(GameObject go,bool value) {if(go && go.activeSelf!=value)go.SetActive(value);}
    static Quaternion X(float a) => Quaternion.Euler(a,0,0);

    public void Pose(float t,float stride,float motion)
    {
        for(int i=0;i<7;i++)
        {
            var p=people[i];
            if(Application.isPlaying && !p.body.isVisible)continue;
            var j=p.joints;
            float cycle=Mathf.Repeat(t*(.61f+i*.041f)+.37f*i,1);
            bool saw=i%3==1;
            float swing=Mathf.Sin(cycle*6.283185f);
            float windup=Mathf.Pow(Mathf.Sin(Mathf.PI*cycle),4f);
            if(i==0 && flash>0 && !wrong)windup=0;
            float bend=saw ? -15-4*swing : -13+8*windup;
            j[1].localRotation=Quaternion.Euler(bend,2.8f*swing,0);
            j[2].localRotation=Quaternion.Euler(-14+4*swing,7*Mathf.Sin(t*.82f+i),0);
            j[3].localRotation=X(31-bend*.33f);
            j[4].localRotation=X(46+2*swing);
            j[5].localRotation=X(saw?46+13*swing:39+25*windup);
            j[6].localRotation=X(saw?51-9*swing:62+39*windup);
            j[7].localRotation=X(9); j[8].localRotation=X(-13);
            j[9].localRotation=X(-7);j[10].localRotation=X(-3);
        }
        var b=people[7].joints;
        float s=Mathf.Sin(stride)*motion;
        b[1].localRotation=Quaternion.Euler(-2,4*s,1.4f*s);
        b[2].localRotation=Quaternion.Euler(-3+1.5f*Mathf.Sin(t*1.5f),5*Mathf.Sin(t*.72f),0);
        b[3].localRotation=X(-22*s+6); b[4].localRotation=X(12);
        b[5].localRotation=X(6+2*s); b[6].localRotation=X(86-2*s);
        b[7].localRotation=X(23*s); b[8].localRotation=X(-Mathf.Max(0,Mathf.Cos(stride))*28*motion);
        b[9].localRotation=X(-23*s); b[10].localRotation=X(-Mathf.Max(0,-Mathf.Cos(stride))*28*motion);
    }

    void MoveGuide(float dt)
    {
        var g=people[7].root;
        Vector3 offset=player.position-g.position;offset.y=0;
        bool listen=offset.sqrMagnitude<14 || quiz;
        walkBlend=Mathf.MoveTowards(walkBlend,listen?0:1,dt*3);
        // An oval route avoids sudden 180 degree turns at the ends.
        float speed=1.02f*walkBlend;
        float dx=6*Mathf.Cos(path),dz=-1.6f*Mathf.Sin(path);
        float step=speed*dt/Mathf.Max(1.6f,Mathf.Sqrt(dx*dx+dz*dz));
        path=Mathf.Repeat(path+step,2*Mathf.PI);
        walk+=speed*dt*5.85f;
        var home=guideStart+new Vector3(6*Mathf.Sin(path),0,-1.6f*(1-Mathf.Cos(path)));
        // Keep the inner part of the path clear of the winch and benches.
        g.localPosition=home+Vector3.up*(.033f*walkBlend*Mathf.Abs(Mathf.Sin(walk)));
        Vector3 dir=listen?offset:transform.TransformDirection(new Vector3(dx,0,dz));
        if(dir.sqrMagnitude>.01f)g.rotation=Quaternion.RotateTowards(g.rotation,Quaternion.LookRotation(-dir),dt*113f);
    }

    bool Gameplay => combat && combat.player && combat.GameplayActive && !combat.player.IsDead &&
        !JourneyQuranReader.WorldSuspended && !JourneyPlayerSwimming.IsSwimming && !JourneyPlayerCombat.IsMovementBlocked;
    void Update()
    {
        if(Time.unscaledTime>=lookupDue)
        {
            lookupDue=Time.unscaledTime+1;
            if(!combat || !combat.isActiveAndEnabled)combat=FindFirstObjectByType<JourneyPlayerCombat>();
            if(combat && combat.player)player=combat.PlayerTransform;
            if(!view || !view.isActiveAndEnabled)view=Camera.main;
        }
        if(!player || !view){HideUI();return;}
        if(Time.unscaledTime>=checkDue)
        {
            float d=(view.transform.position-transform.position).sqrMagnitude;
            bool low=JourneyGraphicsSettings.MediumActive;
            float detail=low?65:95, cull=low?165:245;
            bool local=d<detail*detail || (player.position-transform.position).sqrMagnitude<39*39;
            Active(near,local);Active(far,!local && d<cull*cull);
            active=local && d<(low?45*45:70*70);
            Active(actors,active);
            checkDue=Time.unscaledTime+(local ? .21f:.6f);
        }
        if(!active || !Gameplay){if(hud && hud.activeSelf)HideUI();return;}
        float dt=Mathf.Min(.08f,Time.deltaTime);
        sim+=dt;
        MoveGuide(dt);
        if(sim>=animationDue)
        {
            animationDue=sim+(JourneyGraphicsSettings.MediumActive ? .05f:.033f);
            Pose(sim,walk,walkBlend);
            if(stage==5)
            {
                var pivot=new Vector3(-10,16.52f,0);
                banner.localRotation=Quaternion.Euler(0,7f*Mathf.Sin(sim*3),0);
                banner.localPosition=pivot-banner.localRotation*pivot;
            }
        }
        if(hoistHeight!=Height)
        {
            hoistHeight=Mathf.MoveTowards(hoistHeight,Height,dt*1.8f);
            SetLift();
        }
        flash=Mathf.Max(0,flash-dt);
        Active(chips.gameObject,flash>0 && !wrong && (stage==2 || stage==3 && lifted==0));
        if(chips.gameObject.activeSelf)
        {
            float u=1-flash/.58f;
            chips.localPosition=new Vector3(-5.7f+.33f*u,1.04f+1.68f*u*(1-u),-11.6f-u*.47f);
            chips.localScale=Vector3.one*(1-u);
        }
        Vector3 localPlayer=transform.InverseTransformPoint(player.position);
        bool inside=localPlayer.z< -6 && localPlayer.z> -41 && Mathf.Abs(localPlayer.x)<27 && Mathf.Abs(localPlayer.y)<5;
        if(!inside){HideUI();return;}
        if(stage==5 && Time.unscaledTime>=finishedUntil){HideUI();return;}
        if(!hud)BuildUI();
        Active(hud,true);
        Active(bundle.gameObject,stage==2);
        if(stage==2)
        {
            bundle.position=combat.player.Feet+Vector3.up*1.21f-player.forward*.37f;
            bundle.rotation=player.rotation;
        }
        Vector3 target=Target();
        Vector3 delta=target-player.position;
        closeEnough=delta.sqrMagnitude<3.45f*3.45f;
        if(stage==5)closeEnough=true;
        if(!closeEnough){quiz=false;showResult=false;}
        Present(target,delta.magnitude);
    }

    Vector3 Target()
    {
        if(stage==0 || stage>=4)return people[7].root.position+Vector3.up;
        return transform.TransformPoint(stage==1?new Vector3(-15,.92f,-12):
            stage==2?new Vector3(-6,1,-11.6f):new Vector3(0,1,-12.1f));
    }

    float Needle => .5f+.5f*Mathf.Sin(sim*2.42f);
    bool InRange() => Gameplay && player && (Target()-player.position).sqrMagnitude<3.45f*3.45f &&
        Time.unscaledTime>=attempt;
    void Act()
    {
        if(stage==5){finishedUntil=0;HideUI();return;}
        if(!InRange())return;
        attempt=Time.unscaledTime+.32f;
        wrong=false;
        if(stage==0 || stage==1)stage++;
        else if(stage==2)
        {
            wrong=Mathf.Abs(Needle-.5f)>.19f;
            flash=.58f;
            if(!wrong)
            {
                Impact(1f+hits*.055f);
                if(++hits>=3)stage=3;
            }
        }
        else if(stage==3)
        {
            if(Mathf.Abs(hoistHeight-Height)>.05f)return;
            Impact(.64f+lifted*.06f);
            if(++lifted>=3)stage=4;
        }
        else if(stage==4)quiz=true;
        else {finishedUntil=0;HideUI();return;}
        lastText=-1;
        Save();
    }

    void Answer(bool correct)
    {
        if(stage!=4 || !quiz || !InRange())return;
        attempt=Time.unscaledTime+.4f;
        if(!correct){wrong=true;flash=1.8f;lastText=-1;return;}
        stage=5;finishedUntil=Time.unscaledTime+7;quiz=false;wrong=false;showResult=true;lastText=-1;
        banner.gameObject.SetActive(true);
        PlayerPrefs.SetInt(saveKey,50);
        JourneyCoinWallet.Add(Mathf.Max(0,reward));
        PlayerPrefs.Save();
    }

    void HideUI()
    {
        Active(hud,false);
        if(bundle)Active(bundle.gameObject,false);
        quiz=false;showResult=false;closeEnough=false;lastText=-1;
    }
    void OnDisable(){HideUI();}
    void OnDestroy(){if(hud)Destroy(hud);if(madeKnock)Destroy(madeKnock);}

    void OnDrawGizmosSelected()
    {
        var m=Gizmos.matrix;
        Gizmos.matrix=transform.localToWorldMatrix;
        Gizmos.color=new Color(.18f,.9f,.8f,.77f);
        Gizmos.DrawWireCube(new Vector3(0,0,0),new Vector3(48,.2f,14));
        Gizmos.color=new Color(1,.74f,.1f,.88f);
        Gizmos.DrawWireCube(new Vector3(0,0,-14.5f),new Vector3(40,.16f,15));
        Gizmos.DrawLine(Vector3.zero,Vector3.forward*13);
        Gizmos.matrix=m;
    }

    GameObject hud;
    RectTransform safe, badge, hand;
    TMP_Text instruction,actionText,yesText,noText;
    Button action,yes,no;
    Image[] progress;
    Image meter;
    int prevMeters=-1;
    static readonly Color Gold=new Color(1f,.756f,.25f);
    static readonly Color Ink=new Color(.035f,.153f,.192f,.96f);
    static readonly Color Mint=new Color(.24f,.94f,.71f);
    static RectTransform RectAt(Transform p,string label,float x,float y,float w,float h)
    {
        var rt=new GameObject(label,typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(p,false);
        rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;
        rt.sizeDelta=new Vector2(w,h);rt.anchoredPosition=new Vector2(x,y);
        return rt;
    }
    static Image Tile(Transform p,string id,float x,float y,float w,float h,Color c)
    {
        var img=RectAt(p,id,x,y,w,h).gameObject.AddComponent<Image>();
        img.color=c;img.raycastTarget=false;
        return img;
    }
    static TMP_Text Prepare(TMP_Text text)
    {
        var localized=text.GetComponent<JourneyLocalizedText>();
        if(localized)localized.enabled=false;
        text.raycastTarget=false;text.alignment=TextAlignmentOptions.Center;
        text.enableAutoSizing=true;text.fontSizeMin=17;text.fontSizeMax=34;
        text.overflowMode=TextOverflowModes.Ellipsis;
        return text;
    }
    Button Choice(Transform host,float x,float width,UnityEngine.Events.UnityAction pressed,out TMP_Text label)
    {
        var b=Instantiate(template,host,false);
        b.gameObject.name="Shipyard choice";
        b.onClick=new Button.ButtonClickedEvent();
        b.onClick.AddListener(pressed);b.interactable=true;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        var rt=(RectTransform)b.transform;
        rt.localScale=Vector3.one;rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;
        rt.anchoredPosition=new Vector2(x,-71);rt.sizeDelta=new Vector2(width,96);
        label=Prepare(b.GetComponentInChildren<TMP_Text>(true));
        b.gameObject.SetActive(true);return b;
    }
    void BuildUI()
    {
        hud=new GameObject("Shipyard | Quest",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(hud,gameObject.scene);
        var canvas=hud.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=114;
        var scaler=hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=0;
        safe=RectAt(hud.transform,"Safe area",0,0,0,0);
        var card=RectAt(safe,"The builders",0,151,760,246);
        card.anchorMin=card.anchorMax=new Vector2(.5f,0);
        Tile(card,"Brass",0,63,754,120,Gold);
        Tile(card,"Ocean",0,63,747,113,Ink);
        for(int i=-1;i<=1;i+=2)
        {
            var gem=Tile(card,"Inlay",i*372,63,29,29,Gold);
            gem.rectTransform.localRotation=Quaternion.Euler(0,0,45);
            Tile(gem.transform,"Stone",0,0,17,17,Ink);
        }
        instruction=Prepare(Instantiate(template.GetComponentInChildren<TMP_Text>(true),card,false));
        instruction.color=Color.white;
        var t=instruction.rectTransform;t.anchorMin=t.anchorMax=t.pivot=Vector2.one*.5f;
        t.anchoredPosition=new Vector2(0,73);t.sizeDelta=new Vector2(684,83);t.localScale=Vector3.one;
        progress=new Image[5];
        for(int j=0;j<5;j++)progress[j]=Tile(card,"Rung",192-96*j,24,86,7,Gold);
        action=Choice(card,0,462,Act,out actionText);
        yes=Choice(card,177,343,()=>Answer(true),out yesText);
        no=Choice(card,-177,343,()=>Answer(false),out noText);
        meter=Tile(card,"Timing",0,3,538,22,Ink);
        Tile(meter.transform,"Strike zone",0,0,202,17,Mint);
        hand=Tile(meter.transform,"Pointer",0,0,12,35,Gold).rectTransform;
        badge=RectAt(safe,"Goal",0,0,56,56);
        var jewel=Tile(badge,"Guide",0,0,40,40,Gold);
        jewel.rectTransform.localRotation=Quaternion.Euler(0,0,45);
        Tile(jewel.transform,"Core",0,0,30,30,Ink);
        Tile(jewel.transform,"Star",0,0,15,15,Mint);
        lastText=-1;
    }
    static string L(string fa,string en,string ar) => JourneyLocalization.Choose(fa,en,ar);
    static void Write(TMP_Text t,string value)
    {
        JourneyLocalizedText.Write(t,value);
        t.enableAutoSizing=true;t.fontSizeMin=16;t.fontSizeMax=34;
    }
    void Present(Vector3 target,float meters)
    {
        var area=Screen.safeArea;
        var screen=new Vector2(Mathf.Max(1,Screen.width),Mathf.Max(1,Screen.height));
        safe.anchorMin=area.min/screen;safe.anchorMax=area.max/screen;
        safe.offsetMin=safe.offsetMax=Vector2.zero;
        var p=view.WorldToScreenPoint(target+Vector3.up*(1.53f+.10f*Mathf.Sin(sim*3)));
        if(p.z<0)p.x=p.x<screen.x*.5f?area.xMax:area.xMin;
        float margin=screen.x*.038f;
        badge.position=new Vector3(Mathf.Clamp(p.x,area.xMin+margin,area.xMax-margin),
            Mathf.Clamp(p.z<0?screen.y*.52f:p.y,area.yMin+screen.y*.38f,area.yMax-screen.y*.15f),0);
        Active(badge.gameObject,!closeEnough);
        Active(meter.gameObject,closeEnough && stage==2);
        if(stage==2)hand.anchoredPosition=new Vector2((Needle-.5f)*532,0);
        bool choosing=closeEnough && quiz;
        Active(action.gameObject,closeEnough && !choosing);
        Active(yes.gameObject,choosing);Active(no.gameObject,choosing);
        int code=stage*1000+hits*100+lifted*10+(closeEnough?1:0)+(quiz?2:0)+(wrong&&flash>0?4:0)+(showResult?8:0);
        int dist=closeEnough?0:Mathf.CeilToInt(meters);
        if(code==lastText && previousLanguage==JourneyLocalization.Language && dist==prevMeters)return;
        lastText=code;prevMeters=dist;previousLanguage=JourneyLocalization.Language;
        for(int j=0;j<5;j++)progress[j].color=j<stage?Mint:j==stage?Gold:new Color(.26f,.4f,.43f);
        string line,button;
        switch(stage)
        {
            case 0:
                line=L("کنار کشتی به دیدار حضرت نوح (ع) برو","Meet Prophet Noah (peace be upon him) beside the ark.","اذهب للقاء النبي نوح عليه السلام بجانب السفينة");
                if(closeEnough)line=L("کشتی هنوز آماده نیست. دوست داری کمک کنی؟","The ark needs a few more hands. Want to help?","السفينة لم تكتمل بعد. هل تود المساعدة؟");
                button=L("من هم کمک می‌کنم","Count me in","سأساعدكم");break;
            case 1:
                line=L("از کنار بشکه‌ها چند تخته بردار","Pick up the planks by the barrels.","خذ بعض الألواح بجانب البراميل");
                button=L("برداشتن تخته‌ها","Pick up planks","أخذ الألواح");break;
            case 2:
                line=!closeEnough?L("تخته‌ها را به نجارِ کنار نردبان برسان","Bring the planks to the carpenter by the ladder.","أوصل الألواح إلى النجار قرب السلم"):
                    wrong&&flash>0?L("یک بار دیگر امتحان کن!","Try again when the marker is green!","حاول مرة أخرى عند اللون الأخضر"):
                    L("وقتی نشان روی سبز رسید، ضربه بزن","Tap when the marker enters the green zone.","اضرب عندما يصل المؤشر إلى اللون الأخضر");
                button=L("چکش بزن","Hammer","اضرب بالمطرقة")+"   "+(hits+1)+" / 3";break;
            case 3:
                line=L("با چرخاندن دسته، تیر چوبی را بالا ببر","Turn the winch to raise the beam.","أدر المقبض لرفع العارضة");
                button=L("بالا بکش","Hoist","ارفع")+"   "+(lifted+1)+" / 3";break;
            case 4:
                line=quiz?wrong&&flash>0?L("به آسمان فکر کن. دوباره انتخاب کن!","Think about the sky and try again.","فكر في السماء وحاول مرة أخرى"):
                    L("در داستان حضرت نوح (ع)، چه اتفاقی افتاد؟","What happened in the story of Prophet Noah?","ماذا حدث في قصة النبي نوح عليه السلام؟"):
                    L("تیر چوبی نصب شد! پیش حضرت نوح (ع) برگرد","The beam is in place! Return to Prophet Noah.","ثبتنا العارضة! عد إلى النبي نوح عليه السلام");
                button=L("پرسش داستان","Story question","سؤال القصة");
                Write(yesText,L("طوفان و سیل","A great flood","الطوفان"));
                Write(noText,L("بارش برف","Snowfall","تساقط الثلج"));break;
            default:
                line=showResult?L("آفرین! پرچم بالا رفت. ستاره گرفتی!","Well done! You raised the flag and earned stars!","أحسنت! رفعت الراية وربحت نجوما"):
                    L("با همکاری هم یک بخش از کشتی را ساختیم","Together we built part of the ark.","بالتعاون بنينا جزءا من السفينة");
                button=L("پایان کار","All done","تم العمل");break;
        }
        if(stage==5 && showResult)line+="  +"+JourneyCoinWallet.Format(reward);
        if(dist>0)line+="   "+dist+L(" متر"," m"," م");
        Write(instruction,line);Write(actionText,button);
    }
}
