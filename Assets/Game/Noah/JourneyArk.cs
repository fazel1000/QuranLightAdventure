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
        public Transform tool;
        public bool elder;
        public Quaternion[] rest;
        public Vector3 hip;
        public float right,ratio;
        public AudioSource sound;
        [NonSerialized] public float lastPhase;
    }
    public TimberCrew timberCrew;
    public Actor[] people;
    public GameObject near,far,actors;
    public Transform lift,ropes,banner,bundle,chips,crank;
    public Button template;
    public JourneyPlayerCombat combat;
    [Range(0,100)] public int reward = 12;
    [Min(0)] public int siteId;
    [Tooltip("Wood impact for timed strikes and builders.")]
    public AudioClip knock;
    const float EndHeight=12.1f;
    string saveKey;
    int stage, hits, lifted, lastText=-1, previousLanguage=-1;
    float sim,walk,walkBlend,path,animationDue,checkDue,lookupDue,attempt,flash,hoistHeight;
    bool closeEnough,active,wrong,showResult;
    Transform player;
    Camera view;
    Vector3 guideStart;
    AudioSource audioSource;

    float finishedUntil;
    void Impact(float pitch)
    {
        audioSource.pitch=pitch;
        audioSource.PlayOneShot(knock);
    }
    void Start()
    {
        if (!portrait || !template || !knock || !winch || people==null || people.Length!=11 || !near || !far)
        {Debug.LogError("Rebuild this shipyard with Tools/Journey/Noah.",this);enabled=false;return;}
        guideStart=people[10].root.localPosition;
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
        lift.localPosition=new Vector3(0,hoistHeight,-18.72f);
        ropes.localPosition=lift.localPosition+Vector3.up*.93f;
        ropes.localScale=new Vector3(1,18.92f-hoistHeight-.93f,1);
    }
    void Save()
    {
        PlayerPrefs.SetInt(saveKey,stage*10+(stage==2?hits:stage==3?lifted:0));
        PlayerPrefs.Save();
    }
    static void Active(GameObject go,bool value) {if(go && go.activeSelf!=value)go.SetActive(value);}
    static Quaternion X(float a) => Quaternion.Euler(a,0,0);

    public static readonly string[] Bones={"Hips","Spine","Head",
        "LeftArm","LeftForeArm","LeftHand","RightArm","RightForeArm","RightHand",
        "LeftUpLeg","LeftLeg","LeftFoot","RightUpLeg","RightLeg","RightFoot",
        "LeftHandMiddle1","RightHandMiddle1"};
    public Transform[] lumber;
    public AudioClip mallet,saw,timber,winch;
    [Tooltip("6 Persian, 6 English, 6 Arabic. Within each group young voices first, then elders.")]
    public AudioClip[] speech;
    float prayer,workSoundDue;
    static float Ease(float t)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(t));
    static void Aim(Transform bone,Transform child,Vector3 direction)
    {
        if(direction.sqrMagnitude>.000001f)
            bone.rotation=Quaternion.FromToRotation(child.position-bone.position,direction)*bone.rotation;
    }
    // Two-link analytic solve with a stable elbow/knee pole in the actor's frame.
    static void Reach(Actor a,int i,Vector3 target,Vector3 pole)
    {
        var j=a.joints;var first=j[i];var second=j[i+1];var end=j[i+2];
        Vector3 line=a.root.TransformPoint(target)-first.position;
        float upper=Vector3.Distance(first.position,second.position);
        float lower=Vector3.Distance(second.position,end.position);
        float d=Mathf.Clamp(line.magnitude,Mathf.Abs(upper-lower)+.0001f,upper+lower-.0001f);
        float along=(upper*upper-lower*lower+d*d)/(2*d);
        Vector3 axis=line.normalized;
        Vector3 bend=Vector3.ProjectOnPlane(a.root.TransformDirection(pole),axis).normalized;
        Aim(first,second,axis*along+bend*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along)));
        Aim(second,end,first.position+axis*d-second.position);
    }
    static void Hand(Actor a,bool right,Vector3 grip,Vector3 direction)
    {
        int i=right?6:3;
        var dir=direction.normalized;
        Reach(a,i,(grip-dir*.077f)*a.ratio,new Vector3((right?1:-1)*a.right*.6f,-1,-.8f));
        Aim(a.joints[i+2],a.joints[right?16:15],a.root.TransformDirection(dir));
    }
    static void Step(Actor a,int joint,float phase,float speed)
    {
        Transform foot=a.joints[joint+2];
        var rot=foot.rotation;
        var basePos=a.root.InverseTransformPoint(foot.position);
        var travel=Vector3.forward*(.19f*Mathf.Sin(phase)*speed);
        var lift=Vector3.up*(.088f*Mathf.Max(0,Mathf.Cos(phase))*Mathf.Abs(speed));
        Reach(a,joint,basePos+(travel+lift)*a.ratio,Vector3.forward);
        foot.rotation=rot;
    }
    void Foley(Actor a,AudioClip clip,float pitch,float volume)
    {
        if(reading || !Application.isPlaying || !a.root.gameObject.activeInHierarchy || !clip || !player || sim<workSoundDue || a.sound.isPlaying ||
           (a.root.position-player.position).sqrMagnitude>13*13)return;
        workSoundDue=sim+.24f;
        a.sound.pitch=pitch;a.sound.volume=volume*(talkUntil>sim?.26f:1);
        a.sound.clip=clip;a.sound.Play();
    }
    void Carry(Actor a,float t)
    {
        // Five physical boards shuttle between two trestles. No spawning or resetting piles.
        int run=Mathf.FloorToInt(t/16)%10;
        int count=run%5;bool back=run>=5;
        float u=Mathf.Repeat(t,16);
        float start=back?18.45f:9,end=back?9:18.45f;
        float outTrip=Ease((u-2)/5.5f),home=Ease((u-9.5f)/5.5f);
        float x=Mathf.Lerp(start,end,outTrip-home);
        a.root.localPosition=new Vector3(x,0,-23.87f);
        float loadedTurn=Ease((u-1.8f)/.93f)*(1-Ease((u-6.78f)/.93f));
        float emptyTurn=Ease((u-9.12f)/.96f)*(1-Ease((u-14.36f)/.96f));
        var heading=Quaternion.Euler(0,180+(back?90:-90)*(loadedTurn-emptyTurn),0);
        a.root.localRotation=heading;
        float pick=Ease((u-.72f)/1.28f),put=Ease((u-7.5f)/1.17f);
        float h=Mathf.Lerp(.745f+.11f*(4-count),1.27f,pick);
        h=Mathf.Lerp(h,.745f+.11f*count,put);
        for(int k=0;k<5;k++)
        {
            lumber[k].localRotation=k==count?heading:Quaternion.identity;
            lumber[k].localPosition=k<count?new Vector3(end,(.745f+.11f*k)*a.ratio,-24.5f):
                k==count?a.root.localPosition+heading*new Vector3(0,h,.42f)*a.ratio:new Vector3(start,(.745f+.11f*(4-k))*a.ratio,-24.5f);
        }
        if(u>=8.67f && a.lastPhase<8.67f)Foley(a,timber,1,.52f);
        a.lastPhase=u;
        if(!a.root.gameObject.activeSelf)return;
        float hold=Ease(u/.72f)*(1-Ease((u-8.67f)/.83f));
        float speed=Mathf.Clamp01(Mathf.Sin(outTrip*Mathf.PI)+Mathf.Sin(home*Mathf.PI));
        float gait=2*Mathf.PI*8*(outTrip+home);
        Step(a,9,gait,speed);Step(a,12,gait+Mathf.PI,speed);
        Tilt(a,hold*(13+Mathf.Max(0,1.25f-h)*74),0);
        for(int s=-1;s<=1;s+=2)
        {
            float side=s*a.right;
            Hand(a,s>0,Vector3.Lerp(new Vector3(.31f*side,.84f,.08f),new Vector3(.32f*side,h-.045f,.42f),hold),new Vector3(0,0,1));
        }
    }
    static void Tilt(Actor a,float bend,float nod)
    {
        var axis=a.root.right;
        a.joints[1].rotation=Quaternion.AngleAxis(bend,axis)*a.joints[1].rotation;
        a.joints[2].rotation=Quaternion.AngleAxis(nod-bend*.43f,axis)*a.joints[2].rotation;
    }
    [HideInInspector] public bool dawnYard;
    // Phase windows have zero velocity at the start and the finish.
    static float Window5(float u,float a,float b,float c,float d)
        => Ease((u-a)/(b-a))*(1-Ease((u-c)/(d-c)));

    // Two steps along the bench. Each foot stays planted until its own lift window.
    static void CrossBench(Actor a,int i,float phase)
    {
        float home=i==0?-7:i==1?7:i==2?-21:i==3?21:i==4?-27:i==5?-6:i==6?27:i==7?13.6f:-16;
        float sign=i%2==0?1:-1;
        float delta=.58f*sign;
        float outward=Ease((phase-6.84f)/1.22f);
        float back=Ease((phase-12.78f)/1.02f);
        float travel=delta*(outward-back);
        var origin=a.root.localPosition;
        origin.x=home+travel;
        a.root.localPosition=origin;
        for(int leg=0;leg<2;leg++)
        {
            int bone=leg==0?9:12;
            var foot=a.joints[bone+2];
            var rotation=foot.rotation;
            var local=a.root.InverseTransformPoint(foot.position);
            float delay=local.x*sign<0?0:1;
            float outStep=Ease((phase-6.84f-.61f*delay)/.61f);
            float inStep=Ease((phase-12.78f-.51f*(1-delay))/.51f);
            float height=.12f*Mathf.Sin(Mathf.PI*(outStep+inStep));
            local.x+=travel-delta*(outStep-inStep);
            local.y+=Mathf.Abs(height);
            Reach(a,bone,local,Vector3.forward);
            foot.rotation=rotation;
        }
    }

    void Craft5(Actor a,int i,float t)
    {
        bool sawyer=i==1 || i==4 || i==7;
        bool shave=i==2 || i==6;
        float hand=a.right;
        float clock=t+i*2.41f;
        float phase=Mathf.Repeat(clock,15+i*.54f);
        CrossBench(a,i,phase);
        float study=Window5(phase,6,6.8f,8.15f,9);
        float rest=Window5(phase,12,12.74f,13.83f,14.84f);
        float greet=speaker==i && sim<talkUntil?Ease((sim-talkStart)*4)*Ease((talkUntil-sim)*3):0;
        float pause=Mathf.Max(study,Mathf.Max(rest,greet));
        float rate=sawyer?(i==4?.72f:i==7?1.03f:1.29f):shave?(i==6?.58f:.83f):(.64f+i*.042f);
        float u=Mathf.Repeat(clock*rate,1);
        float pulse=0.5f-0.5f*Mathf.Cos(u*2*Mathf.PI);
        float surface=1.61f/a.ratio;
        float lean,yaw,pitch;
        var left=new Vector3(-.235f*hand,surface+.025f,.48f);
        Vector3 grip;
        if(sawyer)
        {
            float draw=(pulse-.5f)*(i==4?.42f:.31f);
            float angle=i==7?-.11f:i==4?.12f:0;
            grip=new Vector3((.20f+draw*angle)*hand,surface+.10f,.35f+draw);
            left.x=-.14f*hand;
            lean=22+draw*36; yaw=-draw*52*hand; pitch=3+draw*15;
        }
        else if(shave)
        {
            float push=Window5(u,0,.61f,.66f,1);
            float lift=Window5(u,.62f,.72f,.91f,1);
            grip=new Vector3(.11f*hand,surface+.09f+lift*.095f,.22f+.31f*push);
            left=grip+new Vector3(-.16f*hand,.024f,.085f);
            lean=16+13*push; yaw=hand*(5-10*push); pitch=-lift*12;
        }
        else
        {
            // Anticipation, descending swing, contact and a smaller rebound.
            float swing=Window5(u,.05f,.54f,.61f,.82f)+.14f*Window5(u,.82f,.88f,.9f,.99f);
            if(i==0 && flash>0 && !wrong)swing=0;
            float reach=i==8?.29f:i==3?.21f:.18f;
            grip=new Vector3(hand*(reach+.04f*swing),surface+.115f+(.32f+i*.009f)*swing,.36f-.12f*swing);
            lean=24-17*swing; yaw=hand*(swing*16-7); pitch=87-93*swing;
            if(i==5)left=Vector3.Lerp(left,grip+new Vector3(-hand*.135f,-.045f,0),.76f);
        }
        float contact=shave?.14f:sawyer?.46f:.82f;
        if(u>=contact && a.lastPhase<contact && u-a.lastPhase<.25f && pause<.08f)
            Foley(a,sawyer||shave?saw:i%2==0?knock:mallet,shave?.68f:.88f+.027f*i,shave||sawyer?.23f:.43f);
        a.lastPhase=u;
        float breath=Mathf.Sin(clock*2.12f);
        float shift=.032f*Mathf.Sin(clock*rate*Mathf.PI*2);
        a.joints[0].localPosition=a.hip;
        Tilt(a,Mathf.Lerp(lean,3,pause)+breath,9+8*study-13*rest);
        a.joints[1].rotation=Quaternion.AngleAxis(yaw*(1-pause)+study*12*hand,a.root.up)*a.joints[1].rotation;
        float glance=rest*(i%2==0?36:-34)+study*12*hand;
        if(greet>0 && player)
        {
            var delta=a.root.InverseTransformPoint(player.position);
            glance=Mathf.Lerp(glance,Mathf.Clamp(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,-56,56),greet);
        }
        a.joints[2].rotation=Quaternion.AngleAxis(glance,a.root.up)*a.joints[2].rotation;
        grip=Vector3.Lerp(grip,new Vector3(hand*.31f,1.12f,.24f),pause);
        left=Vector3.Lerp(left,new Vector3(-hand*.13f+shift,1.32f,.4f),study);
        var breakPose=i%3==1?new Vector3(-hand*.32f,1.02f,.06f):
            i%3==0?new Vector3(-hand*.12f+shift,1.56f,.24f):new Vector3(-hand*.49f,1.32f,.35f);
        left=Vector3.Lerp(left,breakPose,rest);
        left=Vector3.Lerp(left,new Vector3(-hand*(.35f+.1f*Mathf.Sin(t*8)),1.46f,.35f),greet);
        a.tool.localPosition=grip*a.ratio;
        a.tool.localRotation=Quaternion.Euler(Mathf.Lerp(pitch,12,pause),study*hand*25,rest*hand*12);
        Hand(a,true,grip,Vector3.forward);
        Hand(a,false,left,new Vector3(0,-.48f+greet*1.6f,1));
    }

    public void Pose(float t,float stride,float motion)
    {
        for(int i=0;i<people.Length;i++)
        {
            var a=people[i];
            if(timberCrew && timberCrew.Owns(i,a.root,t,speaker==i && talkUntil>sim))continue;
            if(i!=9 && !a.root.gameObject.activeSelf)continue;
            if(Application.isPlaying && i<9 && !a.body.isVisible &&
               (player.position-a.root.position).sqrMagnitude>12*12)continue;
            var j=a.joints;
            for(int k=0;k<j.Length;k++)j[k].localRotation=a.rest[k];
            j[0].localPosition=a.hip;
            float side=a.right;
            if(i==9){Active(a.tool.gameObject,false);Carry(a,t);continue;}
            if(i==10)
            {
                Step(a,9,stride,motion);Step(a,12,stride+Mathf.PI,motion);
                float swing=Mathf.Sin(stride)*motion;
                Tilt(a,4+(dawnYard?7:3)*prayer,13*prayer+1.7f*Mathf.Sin(t*1.5f));
                if(dawnYard)
                {
                    float look=16*Mathf.Sin(.65f*t)*motion*(1-prayer);
                    j[2].rotation=Quaternion.AngleAxis(look,a.root.up)*j[2].rotation;
                }
                var grip=new Vector3(.32f*side,1.02f+motion*.082f*Mathf.Max(0,Mathf.Cos(stride)),.25f+.16f*swing);
                grip=Vector3.Lerp(grip,new Vector3(.22f*side,1.26f,.36f),prayer);
                a.tool.localPosition=(grip-Vector3.up*(.24f*prayer))*a.ratio;
                a.tool.localRotation=X(-4*swing);
                Hand(a,true,grip,Vector3.forward);
                Hand(a,false,Vector3.Lerp(new Vector3(-.29f*side,.89f,.09f-.19f*swing),
                    new Vector3(-.18f*side,1.32f,.4f),prayer),new Vector3(0,prayer*.95f,1));
                continue;
            }
            if(dawnYard){Craft5(a,i,t);continue;}
            bool cut=i==1 || i==4 || i==7;
            bool plane=i==2 || i==6;
            float cycle=Mathf.Repeat(t*(cut?.94f:plane?.72f:.77f+i*.046f)+i*.367f,1);
            float beat=Mathf.Sin(cycle*Mathf.PI);
            float up=beat*beat;
            float pause=Ease((Mathf.Sin(t*.83f+i*2.5f)-.84f)*7);
            if(i==0 && flash>0 && !wrong)up=0;
            if(cycle<a.lastPhase && pause<.12f && Mathf.Repeat(t+i*4.71f,21)<8 && !(speaker==i && talkUntil>sim))
                Foley(a,cut||plane?saw:i%2==0?knock:mallet,plane?.76f:.96f+i*.026f,cut||plane?.22f:.39f);
            a.lastPhase=cycle;
            up=Mathf.Lerp(up,.22f,pause);
            Tilt(a,19+(cut||plane?8*up:-9*up)-11*pause,9+2*beat-20*pause);
            j[2].rotation=Quaternion.AngleAxis(13*pause*Mathf.Sin(t*3+i),a.root.up)*j[2].rotation;
            var p=cut||plane?new Vector3(.2f*side,1.17f,.295f+.235f*up):
                new Vector3(.21f*side,1.15f+.235f*up,.285f+.057f*up);
            // Staggered tasks: change grip, inspect the timber, wipe the brow and greet the player.
            float phase=Mathf.Repeat(t+i*4.71f,21);
            float rest=Ease((phase-13)/.7f)*(1-Ease((phase-16)/.7f));
            float inspect=Ease((phase-8)/.68f)*(1-Ease((phase-10)/.68f));
            float salute=speaker==i && talkUntil>sim?Ease((talkUntil-sim)*3)*Ease((sim-talkStart)*4):0;
            float breakTime=Mathf.Max(salute,rest);
            var left=new Vector3(-.24f*side,1.056f,.5f);
            float shift=.083f*Mathf.Sin(t*1.72f+i);
            p.x+=shift;
            p=Vector3.Lerp(p,new Vector3(.21f*side,1.34f,.425f),inspect);
            p=Vector3.Lerp(p,new Vector3(.35f*side,1.12f,.21f),breakTime);
            Tilt(a,10*inspect-15*breakTime,12*inspect-7*breakTime);
            j[1].rotation=Quaternion.AngleAxis(7*Mathf.Sin(cycle*6.283f)*up+14*inspect,a.root.up)*j[1].rotation;
            if(salute>0 && player)
            {
                Vector3 gaze=a.root.InverseTransformPoint(player.position);
                float yaw=Mathf.Clamp(Mathf.Atan2(gaze.x,gaze.z)*Mathf.Rad2Deg,-54,54);
                j[2].rotation=Quaternion.AngleAxis(yaw*salute,a.root.up)*j[2].rotation;
            }
            left=Vector3.Lerp(left,new Vector3(-.15f*side+shift,1.15f,.47f),inspect);
            var gesture=i%3==0?new Vector3(-.11f*side+shift,1.56f,.27f):
                i%3==1?new Vector3(-.47f*side,1.19f,.21f):new Vector3(-.25f*side,1.44f,.35f);
            left=Vector3.Lerp(left,gesture,rest);
            left=Vector3.Lerp(left,new Vector3(-.41f*side+.10f*Mathf.Sin(8*t),1.54f,.27f),salute);
            a.tool.localPosition=p*a.ratio;
            a.tool.localRotation=X(cut||plane?0:90-82*up);
            Hand(a,true,p,Vector3.forward);
            Hand(a,false,left,new Vector3(0,-.39f+salute*2,1));
        }
    }
    int speaker=-1;float talkStart;
    GameObject talkCanvas;
    TMP_Text subtitle;
    RectTransform[] buttons;
    RectTransform talkHint;
    AudioSource speechSource;
    float talkUntil,buttonDue;
    int lastYoung=-1,lastOld=-1,spokenLanguage=-1;
    static string Line(int n)
    {
        switch(n)
        {
            case 0:return L("صدای چکش رو می‌شنوی؟ هر میخ تخته‌های کشتی رو محکم‌تر می‌کنه.","Hear that tapping? Every nail helps hold the ark together.","أتسمع الطرق؟ كل مسمار يثبت ألواح السفينة.");
            case 1:return L("می‌تونی چند تا تخته برامون بیاری؟","Could you bring us some planks?","هل تحضر لنا بعض الألواح؟");
            case 2:return L("سلام دوست خوبم! ان‌شاءالله تو هم با پیامبر خدا، حضرت نوح، همسفر می‌شی؟","Peace be with you, my friend. Will you come aboard with Prophet Noah?","أهلا يا صديقي! هل ستسافر معنا في سفينة نبي الله نوح إن شاء الله؟");
            case 3:return L("اون تیر چوبی رو می‌بینی؟ با کمک هم بردیمش بالا!","See that beam up there? We lifted it together!","أترى تلك العارضة؟ رفعناها معا!");
            case 4:return L("درود بر نبی خدا حضرت نوح، علیه‌السلام. خدایا ما رو از نجات‌یافتگان قرار بده.","Peace be upon Noah, the prophet of God. O God, guide us and keep us safe from the flood.","السلام على نبي الله نوح، عليه السلام. اللهم اجعلنا من الناجين.");
            default:return L("بیا با هم ساختن کشتی رو تموم کنیم!","Shall we finish the ark together?","ما رأيك أن نكمل بناء السفينة معا؟");
        }
    }
    void Speak(int index)
    {
        if(!Gameplay || reading || climbing || sim<talkUntil || !people[index].root.gameObject.activeInHierarchy ||
           (people[index].root.position-player.position).sqrMagnitude>13*13)return;
        speaker=index;talkStart=sim;
        bool old=people[index].elder;
        int prev=old?lastOld:lastYoung;
        int choice=prev<0?UnityEngine.Random.Range(0,3):(prev+UnityEngine.Random.Range(1,3))%3;
        if(old)lastOld=choice;else lastYoung=choice;
        int line=choice+(old?3:0);
        spokenLanguage=JourneyLocalization.Language;
        string text=Line(line);
        Write(subtitle,text);Active(subtitle.transform.parent.gameObject,true);
        var audio=speech[spokenLanguage*6+line];
        talkUntil=sim+(audio?audio.length+.27f:Mathf.Clamp(text.Length*.095f,3,9));
        if(audio){speechSource.pitch=.98f+.013f*(index%5);speechSource.clip=audio;speechSource.Play();}
#if UNITY_ANDROID && !UNITY_EDITOR
        else if(!AudioListener.pause && AudioListener.volume>.01f)
        {
            if(reader==null)reader=new Reader();
            reader.Request(text,spokenLanguage,old,AudioListener.volume);
        }
#endif
    }
#if UNITY_ANDROID && !UNITY_EDITOR
    Reader reader;
    // Use the device's installed offline voice only when a recorded clip is absent.
    sealed class Reader : AndroidJavaProxy
    {
        AndroidJavaObject engine;
        volatile int status;
        string pending;
        int language;
        float pitch,volume;
        public Reader():base("android.speech.tts.TextToSpeech$OnInitListener"){}
        [UnityEngine.Scripting.Preserve]
        public void onInit(int result){status=result==0?1:-1;}
        public void Request(string line,int lang,bool old,float level)
        {
            pending=line;language=lang;pitch=old?.84f:.96f;volume=level;
            if(engine!=null || status<0)return;
            try
            {
                using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
                    engine=new AndroidJavaObject("android.speech.tts.TextToSpeech",activity,this);
            }
            catch(Exception e){status=-1;Debug.LogWarning(e.Message);}
        }
        public void Tick()
        {
            if(status!=1 || pending==null || engine==null)return;
            string message=pending;pending=null;
            try
            {
                using(var locale=new AndroidJavaObject("java.util.Locale",language==0?"fa":language==2?"ar":"en",language==0?"IR":language==2?"SA":"US"))
                using(var args=new AndroidJavaObject("android.os.Bundle"))
                {
                    if(engine.Call<int>("setLanguage",locale)<0)return;
                    using(var voice=engine.Call<AndroidJavaObject>("getVoice"))
                    {
                        if(voice==null || voice.Call<bool>("isNetworkConnectionRequired"))return;
                        using(var selected=voice.Call<AndroidJavaObject>("getLocale"))
                            if(selected.Call<string>("getLanguage")!=locale.Call<string>("getLanguage"))return;
                    }
                    args.Call("putFloat","volume",volume);
                    engine.Call<int>("setPitch",pitch);
                    engine.Call<int>("setSpeechRate",.94f);
                    engine.Call<int>("speak",message,0,args,"NoahCrew");
                }
            }
            catch(Exception e){status=-1;Debug.LogWarning(e.Message);}
        }
        public void Stop(bool dispose)
        {
            pending=null;
            if(engine==null)return;
            try{engine.Call<int>("stop");if(dispose)engine.Call("shutdown");}
            catch(Exception e){Debug.LogWarning(e.Message);}
            if(dispose){engine.Dispose();engine=null;}
        }
    }
#endif
    void StopSpeech()
    {
        if(speechSource)speechSource.Stop();
#if UNITY_ANDROID && !UNITY_EDITOR
        reader?.Stop(false);
#endif
        talkUntil=0;
        if(subtitle)Active(subtitle.transform.parent.gameObject,false);
    }
    void Conversation(bool visible)
    {
        if(!visible)
        {
            if(talkCanvas && talkCanvas.activeSelf){StopSpeech();Active(talkCanvas,false);}
            return;
        }
        if(!talkCanvas)
        {
            talkCanvas=new GameObject("Shipyard | Voices",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(talkCanvas,gameObject.scene);
            var c=talkCanvas.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=8;
            speechSource=talkCanvas.AddComponent<AudioSource>();speechSource.playOnAwake=false;
            buttons=new RectTransform[11];
            for(int i=0;i<11;i++)
            {
                int index=i;
                var tile=Tile(talkCanvas.transform,"Talk to builder "+(i+1),0,0,1,1,Color.clear);
                tile.raycastTarget=true;buttons[i]=tile.rectTransform;
                var b=tile.gameObject.AddComponent<Button>();b.targetGraphic=tile;b.transition=Selectable.Transition.None;
                b.onClick.AddListener(()=>{if(index==10)OpenBook();else Speak(index);});
            }
            talkHint=Tile(talkCanvas.transform,"Speech",0,0,64,33,Ink).rectTransform;
            Tile(talkHint,"Tip",0,-16,13,13,Ink).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            for(int i=-1;i<=1;i++)
                Tile(talkHint,"Dot",i*15,0,7,7,Gold).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            var panel=Tile(talkCanvas.transform,"Caption",0,0,960,98,Ink);
            Tile(panel.transform,"Brass",0,-48,960,4,Gold);
            subtitle=Prepare(Instantiate(template.GetComponentInChildren<TMP_Text>(true),panel.transform,false));
            var rt=subtitle.rectTransform;rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;
            rt.anchoredPosition=Vector2.zero;rt.localScale=Vector3.one;rt.sizeDelta=new Vector2(930,87);
            subtitle.color=Color.white;subtitle.gameObject.SetActive(true);Active(panel.gameObject,false);
        }
        Active(talkCanvas,true);
        if(talkUntil>0 && (sim>=talkUntil || JourneyLocalization.Language!=spokenLanguage))StopSpeech();
#if UNITY_ANDROID && !UNITY_EDITOR
        reader?.Tick();
#endif
        if(sim<buttonDue)return;
        buttonDue=sim+.04f;
        var area=Screen.safeArea;
        subtitle.transform.parent.position=new Vector3(area.center.x,area.yMax-area.height*.18f,0);
        subtitle.transform.parent.localScale=Vector3.one*Mathf.Min(area.width/1120f,area.height/790f);
        float best=7*7;
        bool hint=false;
        for(int i=0;i<11;i++)
        {
            if(timberCrew && i==9){Active(buttons[i].gameObject,false);continue;}
            var a=people[i];var rt=buttons[i];
            var pos=a.root.position;
            var p=view.WorldToScreenPoint(pos+Vector3.up*(1.04f*a.ratio));
            bool show=a.root.gameObject.activeInHierarchy && a.body.isVisible && p.z>.1f &&
                (pos-player.position).sqrMagnitude<13*13 && area.Contains(p) &&
                p.x>area.xMin+.15f*area.width && p.x<area.xMax-.17f*area.width && p.y>area.yMin+.25f*area.height;
            Active(rt.gameObject,show);
            if(!show)continue;
            float distance=(pos-player.position).sqrMagnitude;
            if(distance<best && talkUntil<=0)
            {
                var top=view.WorldToScreenPoint(pos+Vector3.up*(2.14f*a.ratio+.04f*Mathf.Sin(sim*3)));
                if(top.y<area.yMax-.13f*area.height)
                {
                    hint=true;best=distance;
                    talkHint.position=new Vector3(top.x,top.y,0);
                    talkHint.localScale=Vector3.one*(area.height/960);
                }
            }
            float h=Mathf.Clamp(Mathf.Abs(view.WorldToScreenPoint(pos+Vector3.up*(1.8f*a.ratio)).y-
                view.WorldToScreenPoint(pos+.44f*a.ratio*Vector3.up).y),Screen.height*.07f,Screen.height*.5f);
            rt.position=new Vector3(p.x,p.y,0);rt.sizeDelta=new Vector2(Mathf.Max(h*.54f,Screen.height*.073f),h);
        }
        Active(talkHint.gameObject,hint);
    }
    void MoveGuide(float dt)
    {
        var g=people[10].root;
        Vector3 offset=player.position-g.position;offset.y=0;
        bool listen=offset.sqrMagnitude<16;
        float period=Mathf.Repeat(sim,dawnYard?36:28);
        bool praying=!listen && (dawnYard ? period>=23 && period<31 : period>=16 && period<22);
        prayer=Mathf.MoveTowards(prayer,praying?1:0,dt*1.25f);
        walkBlend=Mathf.MoveTowards(walkBlend,listen || praying?0:1,dt*3);
        // An oval route avoids sudden 180 degree turns at the ends.
        float speed=1.02f*1.75f*walkBlend;
        float dx=10.5f*Mathf.Cos(path),dz=-2.8f*Mathf.Sin(path);
        float step=speed*dt/Mathf.Max(2.8f,Mathf.Sqrt(dx*dx+dz*dz));
        path=Mathf.Repeat(path+step,2*Mathf.PI);
        walk+=speed*dt*5.85f/1.75f;
        var home=guideStart+new Vector3(10.5f*Mathf.Sin(path),0,-2.8f*(1-Mathf.Cos(path)));
        // Keep the inner part of the path clear of the winch and benches.
        g.localPosition=home+Vector3.up*(.053f*walkBlend*Mathf.Abs(Mathf.Sin(walk)));
        Vector3 dir=listen?offset:transform.TransformDirection(new Vector3(dx,0,dz));
        if(dir.sqrMagnitude>.01f)g.rotation=Quaternion.RotateTowards(g.rotation,Quaternion.LookRotation(dir),dt*113f);
    }

    bool Gameplay => combat && combat.player && combat.GameplayActive && !combat.player.IsDead &&
        !JourneyQuranReader.WorldSuspended && !JourneyPlayerSwimming.IsSwimming && !JourneyPlayerCombat.IsMovementBlocked;
    // Hud 11:25–26, 37–44 and Al-Qamar 54:11–14. Child-friendly narration, not quotations.
    public Texture2D portrait;
    static readonly string[,] Pages={
        {"صدای چکش‌ها را می‌شنوی؟ حضرت نوح (ع) مردم را به پرستش خدای یکتا دعوت می‌کرد. خدا به او خبر داد که سیلی بزرگ در راه است و به او فرمان داد کشتی بسازد.",
         "Can you hear the hammers? Prophet Noah invited people to worship God alone. God warned Noah that a great flood was coming and told him to build an ark.",
         "هل تسمع طرق المطارق؟ دعا النبي نوح عليه السلام قومه إلى عبادة الله وحده. وأخبره الله بقدوم طوفان عظيم وأمره ببناء سفينة."},
        {"نوح با راهنمایی خدا تخته‌های چوب را به هم وصل کرد. هر بار که گروهی از مردم از کنارش می‌گذشتند، او را مسخره می‌کردند. نوح به خدا اعتماد داشت و کارش را ادامه داد.",
         "Guided by God, Noah fastened wooden planks together. Some people made fun of him as they passed by. Noah trusted God and kept building.",
         "جمع نوح ألواح الخشب وثبتها بهداية الله. وكان بعض قومه يسخرون منه حين يمرون به. وثق نوح بالله وواصل البناء."},
        {"کشتی آماده شد. به فرمان خدا، نوح از هر نوع حیوان یک جفت سوار کشتی کرد. کسانی که ایمان آورده بودند هم سوار شدند. نوح از مسافران خواست با نام خدا راه بیفتند.",
         "The ark was ready. God told Noah to take a pair of each kind of animal on board. The believers joined them. Noah invited everyone to set out in the name of God.",
         "اكتملت السفينة. وبأمر الله حمل نوح فيها من كل نوع من الحيوانات زوجين، وركب معه المؤمنون. ودعاهم نوح إلى بدء رحلتهم باسم الله."},
        {"باران شدیدی بارید و از زمین هم آب جوشید. آب بالا و بالاتر آمد. کشتی از میان موج‌هایی به بزرگی کوه می‌گذشت. خدا نوح و همراهانش را در کشتی حفظ کرد.",
         "Rain poured down and water gushed from the ground. The water rose higher and higher. The ark sailed through waves as big as mountains. God kept Noah and those aboard safe.",
         "هطل المطر بغزارة وتفجرت المياه من الأرض. وارتفع الماء وسارت السفينة بين أمواج كالجبال. حفظ الله نوحًا ومن معه في السفينة."},
        {"به فرمان خدا باران بند آمد و زمین آب را فرو برد. وقتی آب پایین رفت، کشتی روی کوه جودی آرام گرفت. نوح و همراهانش از سیل نجات پیدا کردند. یادت هست نوح چطور در برابر خنده‌های مردم صبر کرد؟",
         "At God’s command the rain stopped and the earth soaked up the water. As the flood went down, the ark came to rest on Mount Judi. Noah and his companions were safe. Remember how patient he was when people laughed?",
         "بأمر الله توقف المطر وابتلعت الأرض ماءها. انحسر الماء واستقرت السفينة على جبل الجودي. نجا نوح ومن معه. هل تذكر كيف صبر نوح حين سخر منه الناس؟"}
    };
    // Question, four options and an explanation. Each language uses the same answer index.
    static readonly int[] Keys={1,3,0,2,1,0,3,2,0,2};
    static readonly string[,] Questions={
        {"چه کسی به نوح فرمان داد کشتی بسازد؟|نجار|خدا|پادشاه|یک مسافر|خدا به نوح فرمان داد و او را راهنمایی کرد.",
         "Who told Noah to build the ark?|A carpenter|God|A king|A traveller|God gave Noah the command and guided him.",
         "من أمر نوحًا ببناء السفينة؟|نجار|الله|ملك|مسافر|الله أمر نوحًا وأرشده."},
        {"چرا کشتی لازم بود؟|برای ماهیگیری|برای مسابقه|برای خرید|برای نجات از سیل|سیل بزرگی در راه بود.",
         "Why was the ark needed?|For fishing|For a race|For shopping|To survive the flood|A great flood was coming.",
         "لماذا احتاجوا إلى السفينة؟|للصيد|للسباق|للتسوق|للنجاة من الطوفان|كان طوفان عظيم قادمًا."},
        {"نوح چه چیزی را به هم وصل کرد؟|تخته‌های چوب|برگ‌ها|سنگ‌ها|آجرها|نوح تخته‌های چوب را محکم به هم بست.",
         "What did Noah fasten together?|Wooden planks|Leaves|Stones|Bricks|Noah fastened wooden planks together.",
         "ماذا ثبت نوح بعضه ببعض؟|ألواح الخشب|الأوراق|الحجارة|الطوب|ثبت نوح ألواح الخشب معًا."},
        {"وقتی بعضی‌ها خندیدند، نوح چه کرد؟|کار را رها کرد|پنهان شد|با صبر ادامه داد|کشتی را فروخت|نوح به خدا اعتماد داشت و دست از کار نکشید.",
         "What did Noah do when people laughed?|Gave up|Hid|Kept working patiently|Sold the ark|Noah trusted God and kept building.",
         "ماذا فعل نوح عندما سخروا منه؟|ترك العمل|اختبأ|واصل العمل بصبر|باع السفينة|وثق نوح بالله وواصل البناء."},
        {"از هر نوع حیوان چند تا سوار شدند؟|یکی|یک جفت|سه تا|چهار تا|یک جفت یعنی دو تا.",
         "How many of each kind of animal boarded?|One|A pair|Three|Four|A pair means two.",
         "كم حمل نوح من كل نوع من الحيوانات؟|واحدًا|زوجين|ثلاثة|أربعة|حمل اثنين من كل نوع."},
        {"چه کسانی همراه نوح سوار شدند؟|ایمان‌آورندگان|فقط نجارها|فقط ماهیگیرها|فقط تاجران|کسانی که ایمان داشتند همراه نوح بودند.",
         "Who joined Noah on the ark?|The believers|Only carpenters|Only fishers|Only merchants|Those who believed joined Noah.",
         "من ركب مع نوح؟|المؤمنون|النجارون فقط|الصيادون فقط|التجار فقط|ركب مع نوح الذين آمنوا."},
        {"سفر را با نام چه کسی آغاز کردند؟|ناخدا|پادشاه|نجار|خدا|نوح از مسافران خواست با نام خدا راه بیفتند.",
         "In whose name did they set out?|The captain’s|The king’s|The carpenter’s|God’s|Noah invited them to set out in God’s name.",
         "باسم من بدأت الرحلة؟|القبطان|الملك|النجار|الله|دعاهم نوح إلى بدء الرحلة باسم الله."},
        {"آب سیل از کجا آمد؟|فقط از رود|فقط از دریا|از آسمان و زمین|فقط از چاه|باران بارید و از زمین هم آب جوشید.",
         "Where did the flood water come from?|Only a river|Only the sea|The sky and ground|Only a well|Rain fell and water gushed from the ground.",
         "من أين جاءت مياه الطوفان؟|من نهر فقط|من البحر فقط|من السماء والأرض|من بئر فقط|نزل المطر وتفجر الماء من الأرض."},
        {"موج‌ها به بزرگی چه بودند؟|کوه‌ها|گل‌ها|سنگریزه‌ها|صدف‌ها|کشتی میان موج‌هایی مثل کوه حرکت می‌کرد.",
         "The waves were as big as what?|Mountains|Flowers|Pebbles|Shells|The ark sailed through mountain-sized waves.",
         "بماذا شُبّهت الأمواج؟|بالجبال|بالزهور|بالحصى|بالأصداف|سارت السفينة في موج كالجبال."},
        {"کشتی کجا آرام گرفت؟|کنار بازار|در جنگل|روی کوه جودی|کنار باغ|با پایین رفتن آب، کشتی روی جودی ایستاد.",
         "Where did the ark come to rest?|At a market|In a forest|On Mount Judi|In a garden|As the water fell, the ark rested on Mount Judi.",
         "أين استقرت السفينة؟|قرب السوق|في الغابة|على جبل الجودي|قرب الحديقة|استقرت السفينة على الجودي بعد انحسار الماء."}
    };
    GameObject book,ladderUI;
    RectTransform paper,ladderCard;
    TMP_Text heading,paragraph,feedback,forwardText,backText,ladderText,section;
    Button forwardButton,backButton;
    readonly Button[] options=new Button[4];
    readonly TMP_Text[] optionText=new TMP_Text[4];
    readonly Image[] trail=new Image[10];
    int page,answer=-1,score,bookLanguage;
    float inputAt;
    Sprite corners;
    Texture2D cornerTexture;
    static readonly Color Sea=new Color(.025f,.29f,.32f);
    static readonly Color Cream=new Color(1,.965f,.84f);
    GameObject Overlay(string title,int order)
    {
        var obj=new GameObject(title,typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,gameObject.scene);
        var canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=order;
        return obj;
    }
    Image Soft(Transform parent,string title,float x,float y,float w,float h,Color color)
    {
        if(!corners)
        {
            cornerTexture=new Texture2D(64,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int i=0;i<64;i++)for(int j=0;j<64;j++)
            {
                var edge=new Vector2(Mathf.Max(0,Mathf.Abs(i-31.5f)-8),Mathf.Max(0,Mathf.Abs(j-31.5f)-8));
                cornerTexture.SetPixel(i,j,new Color(1,1,1,Mathf.Clamp01(24-edge.magnitude)));
            }
            cornerTexture.Apply(false,true);
            corners=Sprite.Create(cornerTexture,new Rect(0,0,64,64),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*25);
        }
        var bg=Tile(parent,title,x,y,w,h,color);bg.sprite=corners;bg.type=Image.Type.Sliced;
        return bg;
    }
    TMP_Text Label(Transform parent,float x,float y,float w,float h,Color color)
    {
        var txt=Prepare(Instantiate(template.GetComponentInChildren<TMP_Text>(true),parent,false));
        var rt=txt.rectTransform;rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;
        rt.localScale=Vector3.one;rt.anchoredPosition=new Vector2(x,y);rt.sizeDelta=new Vector2(w,h);
        txt.color=color;txt.gameObject.SetActive(true);txt.overflowMode=TextOverflowModes.Overflow;
        return txt;
    }
    static void Say(TMP_Text label,string value,float size)
    {
        Write(label,value);label.fontSizeMin=15;label.fontSizeMax=size;
        label.textWrappingMode=TextWrappingModes.Normal;
    }
    Button BookButton(Transform parent,float x,float y,float w,float h,Color bg,Color fg,
        UnityEngine.Events.UnityAction callback,out TMP_Text txt)
    {
        var image=Soft(parent,"Choice",x,y,w,h,bg);image.raycastTarget=true;
        var button=image.gameObject.AddComponent<Button>();button.targetGraphic=image;
        button.navigation=new Navigation{mode=Navigation.Mode.None};button.onClick.AddListener(callback);
        txt=Label(image.transform,0,0,w-24,h-8,fg);
        return button;
    }
    void MakeBook()
    {
        book=Overlay("Noah | Storybook",412);
        var shade=Tile(book.transform,"Shade",0,0,1,1,new Color(.008f,.05f,.11f,.83f));
        shade.raycastTarget=true;shade.rectTransform.anchorMin=Vector2.zero;shade.rectTransform.anchorMax=Vector2.one;
        paper=Soft(book.transform,"Gold leaf",0,0,1380,736,Gold).rectTransform;
        Soft(paper,"Frame",0,0,1370,726,Ink);
        Soft(paper,"Paper",218,0,905,694,Cream);
        Soft(paper,"Sea",-454,0,418,694,Sea);
        for(int i=0;i<13;i++)
        {
            var gem=Tile(paper,"Star",-631+(i*83)%350,72+(i*47)%140,8,8,i%2==0?Gold:Mint);
            gem.rectTransform.localRotation=Quaternion.Euler(0,0,45);
        }
        var art=RectAt(paper,"The ark",-455,0,412,412).gameObject.AddComponent<RawImage>();
        art.texture=portrait;art.raycastTarget=false;
        heading=Label(paper,-454,262,392,110,Cream);
        section=Label(paper,-454,-238,388,77,Color.white);
        for(int j=0;j<10;j++)trail[j]=Tile(paper,"Progress",-607+j*34,-293,25,9,Gold);
        paragraph=Label(paper,218,135,805,222,Ink);
        feedback=Label(paper,218,-167,811,77,Sea);
        for(int j=0;j<4;j++)
        {
            int selected=j;
            options[j]=BookButton(paper,0,0,393,92,Sea,Color.white,()=>ChooseAnswer(selected),out optionText[j]);
        }
        forwardButton=BookButton(paper,405,-268,410,91,Gold,Ink,AdvanceBook,out forwardText);
        backButton=BookButton(paper,-20,-268,276,91,Sea,Color.white,PreviousPage,out backText);
        BookButton(paper,561,297,148,66,Ink,Cream,CloseBook,out closeText);
    }
    TMP_Text closeText;
    void OpenBook()
    {
        if(!CanInteract() || climbing || reading || !combat.player.Player.IsControllable ||
           (people[10].root.position-player.position).sqrMagnitude>13*13)return;
        if(!book)MakeBook();
        if(page>=15){page=score=0;answer=-1;}
        reading=true;HoldPlayer();
        openedAt=Time.unscaledTime;
        HideUI();Conversation(false);Active(ladderUI,false);Active(book,true);
        foreach(var actor in people)if(actor.sound && actor.sound.isPlaying)actor.sound.Stop();
        PaintPage();FitPaper();
    }
    float openedAt;
    void FitPaper()
    {
        var a=Screen.safeArea;
        paper.position=new Vector3(a.center.x,a.center.y,0);
        paper.localScale=Vector3.one*Mathf.Min(a.width/1430,a.height/770)*(.88f+.12f*Ease((Time.unscaledTime-openedAt)*5));
    }
    void PaintPage()
    {
        bookLanguage=JourneyLocalization.Language;
        inputAt=Time.unscaledTime+.23f;
        bool story=page<5,done=page==15;
        int q=page-5;
        var fields=story||done?null:Questions[q,bookLanguage].Split('|');
        Say(heading,L("کشتی حضرت نوح (ع)","Noah’s Ark","سفينة نوح عليه السلام"),42);
        Say(closeText,L("بستن","Close","إغلاق"),29);
        Say(section,done?L("پایان سفر","Journey complete","نهاية الرحلة"):
            (story?L("داستان","Story","القصة"):L("پرسش","Question","السؤال"))+"   "+
            JourneyCoinWallet.Format(story?page+1:q+1)+" / "+JourneyCoinWallet.Format(story?5:10),34);
        for(int i=0;i<10;i++)
        {
            Active(trail[i].gameObject,!story || i%2==0);
            trail[i].color=i<(story?2*page+1:q+1)?Gold:Ink;
        }
        var rt=paragraph.rectTransform;
        rt.anchoredPosition=new Vector2(218,story||done?53:192);
        rt.sizeDelta=new Vector2(802,story||done?392:132);
        string summary=L("آفرین! تعداد پاسخ‌های درست تو","Well done! Your score","أحسنت! عدد إجاباتك الصحيحة");
        Say(paragraph,done?summary+"\n"+JourneyCoinWallet.Format(score)+" / "+JourneyCoinWallet.Format(10):
            story?Pages[page,bookLanguage]:fields[0],done?54:story?43:40);
        for(int i=0;i<4;i++)
        {
            Active(options[i].gameObject,!story && !done);
            if(story || done)continue;
            var pos=(RectTransform)options[i].transform;
            pos.anchoredPosition=new Vector2(218+((i%2==0)==(bookLanguage==1)?-207:207),56-111*(i/2));
            options[i].image.color=answer<0?Sea:i==Keys[q]?new Color(.02f,.46f,.27f):
                i==answer?new Color(.68f,.22f,.12f):new Color(.23f,.34f,.38f);
            Say(optionText[i],fields[i+1],34);
        }
        string note=story?L("هود، ۲۵ و ۳۷ تا ۴۴   •   قمر، آیات ۱۱ تا ۱۴","Hud 25, 37–44   •   Al-Qamar 11–14","هود ٢٥، ٣٧–٤٤   •   القمر ١١–١٤"):
            done?L("از صبر نوح چه یاد گرفتی؟","What did you learn from Noah’s patience?","ماذا تعلمت من صبر نوح؟"):
            answer<0?L("یک پاسخ را انتخاب کن","Choose one answer","اختر إجابة واحدة"):
            (answer==Keys[q]?L("درست بود! ","Correct! ","أحسنت! "):L("پاسخ درست سبز شد. ","The right answer is green. ","الإجابة الصحيحة باللون الأخضر. "))+fields[5];
        Say(feedback,note,30);
        Active(forwardButton.gameObject,story || done || answer>=0);
        Active(backButton.gameObject,page>0);
        Say(backText,done?L("دوباره","Try again","إعادة"):story?L("صفحه قبل","Back","السابق"):L("شروع دوباره","Restart","من البداية"),32);
        Say(forwardText,done?L("پایان","Finish","إنهاء"):page==4?L("شروع پرسش‌ها","Start quiz","ابدأ الأسئلة"):
            page==14?L("نتیجه","Results","النتيجة"):L("ادامه","Next","التالي"),36);
    }
    void ChooseAnswer(int n)
    {
        if(!reading || page<5 || page>14 || answer>=0 || Time.unscaledTime<inputAt)return;
        answer=n;if(n==Keys[page-5])score++;
        PaintPage();
    }
    void PreviousPage()
    {
        if(!reading || Time.unscaledTime<inputAt)return;
        if(page>=5){page=score=0;answer=-1;}else if(page>0)page--;
        PaintPage();
    }
    void AdvanceBook()
    {
        if(!reading || Time.unscaledTime<inputAt)return;
        if(page==15){CloseBook();return;}
        if(page>=5 && answer<0)return;
        page++;answer=-1;PaintPage();
        if(page==15)
        {
            PlayerPrefs.SetInt(saveKey+".best",Mathf.Max(score,PlayerPrefs.GetInt(saveKey+".best",0)));
            PlayerPrefs.Save();
            if(stage==4)CompleteYard();
        }
    }
    internal bool DesktopBusy => reading || climbing;
    internal void DesktopBack() { if (reading) CloseBook(); }
    internal bool DesktopAction(Button pointed)
    {
        if (!isActiveAndEnabled || DesktopBusy || !Gameplay) return false;
        if (pointed)
        {
            if (!pointed.IsInteractable() || !pointed.isActiveAndEnabled) return false;
            if (pointed == action || (ladderCard && pointed.transform.IsChildOf(ladderCard)))
            { pointed.onClick.Invoke(); return true; }
            if (buttons != null)
                foreach (var rt in buttons)
                    if (rt && pointed.transform == rt) { pointed.onClick.Invoke(); return true; }
            return false;
        }
        if (ladderUI && ladderUI.activeInHierarchy) { StartClimb(); return true; }
        if (action && action.isActiveAndEnabled && action.IsInteractable() && closeEnough)
        { Act(); return true; }
        return false;
    }

    void CloseBook()
    {
        if(!reading)return;
        ReleaseOverlay();
        if(stage==5 && showResult)finishedUntil=Time.unscaledTime+7;
    }
    GameObject climbGuard;
    bool reading,climbing,descending,previousJump,previousControl,oldEnabled,oldMotion;
    float climbTime,climbX,ladderCooldown;
    Vector3 entry,landing,lower,upper;
    Quaternion entryYaw;
    GameCreator.Runtime.Characters.Character held;
    Animator climber;
    readonly System.Collections.Generic.List<Collider> solids=new System.Collections.Generic.List<Collider>();
    readonly Transform[] limbs=new Transform[12];
    readonly Quaternion[] beforePose=new Quaternion[12];
    bool posed;
    static readonly HumanBodyBones[] LimbNames={
        HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,
        HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot};
    bool CanInteract()=>Gameplay && combat.player.isActiveAndEnabled && combat.player.Player.IsControllable &&
        !LightBrushPuzzle.IsMovementBlocked && !JourneyVoiceBoard.IsPointerCaptured &&
        !JourneyStoneThrowController.IsMovementBlocked;
    void HoldPlayer()
    {
        held=combat.player;
        previousControl=held.Player.IsControllable;previousJump=held.Motion.CanJump;
        held.Motion.StopToDirection(1);held.Player.IsControllable=false;held.Motion.CanJump=false;
        RightScreenDragArea.Capture(this);
    }
    bool AtLadder(out bool top,out float x)
    {
        Vector3 feet=transform.InverseTransformPoint(combat.player.Feet);
        top=feet.y>5;x=feet.x<0?-10:10;
        float z=top?-16.72f:-20.02f;
        return Mathf.Abs(feet.x-x)<1.48f && Mathf.Abs(feet.z-z)<(top?1.32f:1.68f) &&
            Mathf.Abs(feet.y-(top?6.4f:0))<.65f && combat.player.Driver.IsGrounded;
    }
    bool LadderPrompt()
    {
        if(!CanInteract() || Time.unscaledTime<ladderCooldown || !AtLadder(out bool top,out _))
        {Active(ladderUI,false);return false;}
        if(!ladderUI)
        {
            ladderUI=Overlay("Scaffold | Ladder",225);
            ladderCard=RectAt(ladderUI.transform,"Climb",0,0,440,104);
            BookButton(ladderCard,0,0,440,104,Gold,Ink,StartClimb,out ladderText);
        }
        if(!ladderUI.activeSelf || promptTop!=top || promptLanguage!=JourneyLocalization.Language)
        {
            promptLanguage=JourneyLocalization.Language;promptTop=top;
            Say(ladderText,top?L("پایین رفتن از نردبان","Climb down","انزل السلم"):
                L("بالا رفتن از نردبان","Climb up","اصعد السلم"),36);
        }
        Active(ladderUI,true);
        var a=Screen.safeArea;
        ladderCard.position=new Vector3(a.center.x,a.yMin+.15f*a.height,0);
        ladderCard.localScale=Vector3.one*Mathf.Min(a.width/1410,a.height/740);
        return true;
    }
    int promptLanguage=-1;
    bool promptTop;
    void StartClimb()
    {
        if(climbing || reading || !CanInteract() || !AtLadder(out descending,out climbX))return;
        lower=new Vector3(climbX,0,-20.02f);
        upper=new Vector3(climbX,6.42f,-16.64f);
        if(descending)
        {
            var origin=transform.TransformPoint(lower+Vector3.up*1.15f);
            if(!Physics.Raycast(origin,Vector3.down,out RaycastHit ground,2.25f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return;
            float y=transform.InverseTransformPoint(ground.point).y;
            if(Mathf.Abs(y)>.63f)return;
            lower.y=y+.04f;
        }
        landing=transform.TransformPoint(descending?lower:upper);
        HoldPlayer();
        entry=held.Feet;entryYaw=held.transform.rotation;oldEnabled=held.enabled;
        climbing=true;climbTime=0;
        if(!climbGuard)
        {
            climbGuard=Overlay("Ladder | Input",224);
            var shield=Tile(climbGuard.transform,"Travel",0,0,1,1,Color.clear);
            shield.raycastTarget=true;shield.rectTransform.anchorMin=Vector2.zero;shield.rectTransform.anchorMax=Vector2.one;
        }
        Active(climbGuard,true);
        held.Driver.ResetVerticalVelocity();
        climber=combat.playerAnimator;
        if(climber)
        {
            oldMotion=climber.applyRootMotion;climber.applyRootMotion=false;
            if(climber.isHuman)
                for(int i=0;i<limbs.Length;i++)limbs[i]=climber.GetBoneTransform(LimbNames[i]);
        }
        solids.Clear();
        foreach(var c in held.GetComponentsInChildren<Collider>(true))
            if(c.enabled){solids.Add(c);c.enabled=false;}
        held.enabled=false;
        HideUI();Conversation(false);Active(ladderUI,false);
    }
    const float Duration=4.8f;
    Vector3 ClimbFeet(float u)
    {
        float t=descending?1-u:u;
        float f=Mathf.Clamp01((t-.13f)/.72f);
        Vector3 basePoint=transform.TransformPoint(new Vector3(climbX,lower.y,-19.75f));
        Vector3 edge=transform.TransformPoint(new Vector3(climbX,6.49f,-18.24f));
        if(t<.13f)return Vector3.Lerp(descending?landing:entry,basePoint,Ease(t/.13f));
        if(t>.85f)return Vector3.Lerp(edge,descending?entry:landing,Ease((t-.85f)/.15f));
        return Vector3.Lerp(basePoint,edge,f);
    }
    void RestoreLimbs()
    {
        if(!posed)return;
        for(int i=0;i<12;i++)if(limbs[i])limbs[i].localRotation=beforePose[i];
        posed=false;
    }
    void LateUpdate()
    {
        if(!climbing || !held)return;
        float u=climbTime/Duration;
        var yaw=Quaternion.Slerp(entryYaw,transform.rotation,Ease(u*9));
        held.transform.SetPositionAndRotation(ClimbFeet(u)+Vector3.up*(held.Motion.Height*.5f),yaw);
        if(!climber || !climber.isHuman)return;
        float blend=Ease(u*8)*Ease((1-u)*8);
        float f=Mathf.Clamp01(((descending?1-u:u)-.13f)/.72f);
        for(int i=0;i<12;i++)if(limbs[i])beforePose[i]=limbs[i].localRotation;
        posed=true;
        for(int i=0;i<12;i+=3)
        {
            var a=limbs[i];var b=limbs[i+1];var c=limbs[i+2];
            if(!a || !b || !c)continue;
            float side=i%6==0?-1:1;
            bool arm=i<6;
            float wave=side*(arm?1:-1)*Mathf.Sin(f*16*Mathf.PI);
            Vector3 target=a.position+transform.forward*(arm?.46f:.20f)+
                transform.up*(arm?.16f+.19f*wave:-.46f-.15f*wave)+transform.right*(side*.06f);
            Vector3 line=target-a.position;
            float m=Vector3.Distance(a.position,b.position),n=Vector3.Distance(b.position,c.position);
            float d=Mathf.Clamp(line.magnitude,Mathf.Abs(m-n)+.0001f,m+n-.0001f);
            float along=(m*m-n*n+d*d)/(2*d);
            Vector3 pole=arm?-transform.up+side*transform.right*.65f:transform.forward;
            Vector3 bend=Vector3.ProjectOnPlane(pole,line).normalized;
            Quaternion ra=a.rotation,rb=b.rotation;
            Aim(a,b,line.normalized*along+bend*Mathf.Sqrt(Mathf.Max(0,m*m-along*along)));
            Aim(b,c,target-b.position);
            Quaternion ta=a.rotation,tb=b.rotation;
            a.rotation=Quaternion.Slerp(ra,ta,blend);b.rotation=Quaternion.Slerp(rb,tb,blend);
        }
    }
    bool HandleOverlay()
    {
        RestoreLimbs();
        if(!reading && !climbing)
        {
            if(!active || !Gameplay || !player || !view)Active(ladderUI,false);
            return false;
        }
        if(!held || !combat || combat.player!=held || !Gameplay || !view)
        {ReleaseOverlay();return true;}
        if(reading)
        {
            if(bookLanguage!=JourneyLocalization.Language)PaintPage();
            FitPaper();return true;
        }
        climbTime+=Mathf.Min(.08f,Time.deltaTime);
        if(climbTime>=Duration)ReleaseOverlay();
        return true;
    }
    void ReleaseOverlay()
    {
        Active(book,false);Active(ladderUI,false);Active(climbGuard,false);
        if(!reading && !climbing)return;
        RestoreLimbs();
        RightScreenDragArea.Release(this);
        if(climbing)
        {
            if(held)
            {
                if(!held.IsDead)
                {
                    bool arrived=climbTime>=Duration;
                    held.Driver.SetPosition(arrived?landing:entry);
                    held.Driver.SetRotation(arrived?transform.rotation:entryYaw);
                    held.Driver.ResetVerticalVelocity();
                }
                held.enabled=oldEnabled;
            }
            if(climber)climber.applyRootMotion=oldMotion;
            foreach(var c in solids)if(c)c.enabled=true;
            solids.Clear();climber=null;
            ladderCooldown=Time.unscaledTime+.45f;
        }
        if(held)
        {
            held.Motion.CanJump=previousJump;
            if(!held.IsDead)held.Player.IsControllable=previousControl;
        }
        held=null;climbing=reading=false;
    }

    void Update()
    {
        if(Time.unscaledTime>=lookupDue)
        {
            lookupDue=Time.unscaledTime+1;
            if(!combat || !combat.isActiveAndEnabled)combat=FindFirstObjectByType<JourneyPlayerCombat>();
            if(combat && combat.player)player=combat.PlayerTransform;
            if(!view || !view.isActiveAndEnabled)view=Camera.main;
        }
        if(HandleOverlay())
        {
            if((climbing || reading) && active && Time.deltaTime>0)
            {
                sim+=Mathf.Min(.08f,Time.deltaTime);
                if(!reading)MoveGuide(Mathf.Min(.08f,Time.deltaTime));
                if(sim>=animationDue){animationDue=sim+.05f;Pose(sim,walk,reading?0:walkBlend);}
            }
            return;
        }
        if(!player || !view){Conversation(false);HideUI();return;}
        if(Time.unscaledTime>=checkDue)
        {
            float d=(view.transform.position-transform.position).sqrMagnitude;
            bool low=JourneyGraphicsSettings.MediumActive;
            float detail=low?85:120, cull=low?165:245;
            bool local=d<detail*detail || (player.position-transform.position).sqrMagnitude<39*39;
            Active(near,local);Active(far,!local && d<cull*cull);
            active=local && d<(low?58*58:78*78);
            Active(actors,active);
            if(active)
            {
                float radius=low?22:36;
                foreach(var a in people)
                {
                    bool visible=(a.root.position-view.transform.position).sqrMagnitude<radius*radius ||
                        (a.root.position-player.position).sqrMagnitude<14*14;
                    Active(a.root.gameObject,visible);
                }
            }
            checkDue=Time.unscaledTime+(local ? .21f:.6f);
        }
        if(!active || !Gameplay || Time.timeScale<=0){Active(ladderUI,false);Conversation(false);if(hud && hud.activeSelf)HideUI();return;}
        float dt=Mathf.Min(.08f,Time.deltaTime);
        sim+=dt;
        MoveGuide(dt);
        bool prompting=LadderPrompt();
        Conversation(!prompting);
        if(sim>=animationDue)
        {
            animationDue=sim+(JourneyGraphicsSettings.MediumActive ? .05f:.033f);
            Pose(sim,walk,walkBlend);
            if(stage==5)
            {
                var pivot=new Vector3(-10,29.85f,0);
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
            chips.localPosition=new Vector3(-6.7f+.33f*u,1.54f+1.68f*u*(1-u),-20.6f-u*.47f);
            chips.localScale=Vector3.one*(1-u);
        }
        if(prompting){HideUI();return;}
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
        if(!closeEnough){showResult=false;}
        Present(target,delta.magnitude);
    }

    Vector3 Target()
    {
        if(stage==0 || stage>=4)return people[10].root.position+Vector3.up;
        return transform.TransformPoint(stage==1?new Vector3(-15,.92f,-20.6f):
            stage==2?new Vector3(-7,1,-20.6f):new Vector3(0,1,-20.6f));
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
            audioSource.pitch=.96f+lifted*.05f;audioSource.PlayOneShot(winch);
            if(++lifted>=3)stage=4;
        }
        else if(stage==4){OpenBook();return;}
        else {finishedUntil=0;HideUI();return;}
        lastText=-1;
        Save();
    }

    void CompleteYard()
    {
        if(stage!=4)return;
        stage=5;finishedUntil=Time.unscaledTime+7;wrong=false;showResult=true;lastText=-1;
        banner.gameObject.SetActive(true);
        PlayerPrefs.SetInt(saveKey,50);
        JourneyCoinWallet.Add(Mathf.Max(0,reward));
        PlayerPrefs.Save();
    }

    void HideUI()
    {
        Active(hud,false);
        if(bundle)Active(bundle.gameObject,false);
        showResult=false;closeEnough=false;lastText=-1;
    }
    void OnDisable(){ReleaseOverlay();Conversation(false);HideUI();}
    void OnApplicationPause(bool paused){if(paused){StopSpeech();ReleaseOverlay();}}
    void OnDestroy(){if(climbGuard)Destroy(climbGuard);if(book)Destroy(book);if(ladderUI)Destroy(ladderUI);
        if(corners)Destroy(corners);if(cornerTexture)Destroy(cornerTexture);
#if UNITY_ANDROID && !UNITY_EDITOR
        reader?.Stop(true);
#endif
        if(talkCanvas)Destroy(talkCanvas);
        if(hud)Destroy(hud);}

    void OnDrawGizmosSelected()
    {
        var m=Gizmos.matrix;
        Gizmos.matrix=transform.localToWorldMatrix;
        Gizmos.color=new Color(.18f,.9f,.8f,.77f);
        Gizmos.DrawWireCube(new Vector3(0,0,0),new Vector3(94.85f,.2f,26));
        Gizmos.color=new Color(1,.74f,.1f,.88f);
        Gizmos.DrawWireCube(new Vector3(0,0,-20.5f),new Vector3(57,.16f,15));
        Gizmos.DrawLine(Vector3.zero,Vector3.forward*13);
        Gizmos.matrix=m;
    }

    GameObject hud;
    RectTransform safe, badge, hand;
    TMP_Text instruction,actionText;
    Button action;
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

        Active(action.gameObject,closeEnough);

        int code=stage*1000+hits*100+lifted*10+(closeEnough?1:0)+(wrong&&flash>0?4:0)+(showResult?8:0);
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
                line=L("برای خواندن داستان، حضرت نوح (ع) را لمس کن","Tap Noah to read the story.","المس النبي نوحًا لتقرأ القصة.");
                button=L("داستان کشتی","The ark story","قصة السفينة");break;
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
