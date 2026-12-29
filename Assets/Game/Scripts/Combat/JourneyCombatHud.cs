using UnityEngine;
using UnityEngine.UI;
using TMPro;

[DefaultExecutionOrder(1200)]
public sealed class JourneyCombatHud : MonoBehaviour
{
    JourneyPlayerCombat player;
    Canvas canvas;
    RectTransform root;
    JourneyCombatGlyph ring,bar,hit,sight,star,guard;
    Image ball;
    TMP_Text reward,refill,doubleText;
    JourneySkeletonEnemy focus,last;
    Vector3 point,reflectAt;
    float lastHit=-10,lootAt=-10,blockAt=-10;
    bool bonus,manual,cancel;
    Vector2 cursor;
    AudioSource source;
    readonly AudioClip[] tones=new AudioClip[8];
    static readonly Color Gold=new Color32(255,213,65,255), Ice=new Color32(115,249,255,255);
    internal void Init(JourneyPlayerCombat combat)
    {
        player=combat;
        source=combat.effectsSource;
        if(!source) { source=gameObject.AddComponent<AudioSource>(); source.playOnAwake=false; }
        canvas=combat.attackButton.GetComponentInParent<Canvas>(true).rootCanvas;
        var go=new GameObject("Combat feedback",typeof(RectTransform),typeof(CanvasGroup));
        go.layer=canvas.gameObject.layer;
        root=(RectTransform)go.transform;
        root.SetParent(canvas.transform,false);
        root.anchorMin=Vector2.zero; root.anchorMax=Vector2.one;
        root.offsetMin=root.offsetMax=Vector2.zero;
        go.GetComponent<CanvasGroup>().blocksRaycasts=false;
        ring=Make("Golden lock",JourneyCombatGlyph.Shape.Lock,Gold);
        bar=Make("Enemy vitality",JourneyCombatGlyph.Shape.Bar,Gold);
        sight=Make("Free aim",JourneyCombatGlyph.Shape.Reticle,Ice);
        hit=Make("Impact",JourneyCombatGlyph.Shape.Hit,Color.white);
        guard=Make("Perfect parry",JourneyCombatGlyph.Shape.Shield,Ice);
        doubleText=JourneyStarBall.Label(root,"Double",new Vector2(95,50));
        doubleText.text="x2"; doubleText.color=Gold;
        star=Make("Star reward",JourneyCombatGlyph.Shape.Star,new Color(1,1,.4f));
        reward=JourneyStarBall.Label(root,"Stars",new Vector2(98,54));
        refill=JourneyStarBall.Label(root,"Refill",new Vector2(98,54));
        var icon=new GameObject("Ball reward",typeof(RectTransform),typeof(Image));
        icon.layer=go.layer;
        ball=icon.GetComponent<Image>();
        ball.transform.SetParent(root,false);
        ball.raycastTarget=false;
        ball.rectTransform.sizeDelta=new Vector2(46,46);
        ball.sprite=Resources.Load<Sprite>("JourneyStarButton");
        foreach(Transform child in root) child.gameObject.SetActive(false);
        for(int i=0;i<tones.Length;i++) tones[i]=Tone(i);
        player.onRespawn.AddListener(Clear);
    }
    void Clear()
    {
        focus=last=null;
        lastHit=blockAt=lootAt=-10;
        manual=false;
    }
    JourneyCombatGlyph Make(string title,JourneyCombatGlyph.Shape shape,Color color)
    {
        var obj=new GameObject(title,typeof(RectTransform),typeof(JourneyCombatGlyph));
        obj.layer=root.gameObject.layer;
        var g=obj.GetComponent<JourneyCombatGlyph>();
        g.transform.SetParent(root,false);
        g.rectTransform.sizeDelta=new Vector2(130,90);
        g.shape=shape; g.color=color; g.raycastTarget=false;
        return g;
    }
    internal void Aim(JourneySkeletonEnemy enemy,bool drag,Vector2 aim,bool stop)
    { focus=enemy; manual=drag; cursor=aim; cancel=stop; }
    internal void Throw()
    {
        Play(0,player.ballWhoosh);
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if(player.combatHaptics) CandyCoded.HapticFeedback.HapticFeedback.LightFeedback();
#endif
    }
    void Pulse()
    {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if(player.combatHaptics) CandyCoded.HapticFeedback.HapticFeedback.MediumFeedback();
#endif
    }
    internal void Reflect(Vector3 pos)
    {
        blockAt=Time.time; reflectAt=pos;
        Play(3,player.perfectReturn); Pulse();
    }
    internal void Hit(JourneySkeletonEnemy enemy,bool critical,int stars,int balls)
    {
        last=enemy; lastHit=Time.time; point=enemy.HitPoint;
        bonus=critical;
        Pulse();
        if(enemy.IsDead)
        {
            lootAt=Time.time;
            reward.text=stars>0 ? "+"+stars : "";
            refill.text=balls>0 ? "+"+balls : "";
            Play(4,player.victoryChime);
        }
        else if(critical) Play(2,player.preciseHit);
        else Play(1,player.ballImpact);
    }
    internal void BirdSound(AudioSource emitter,AudioClip custom,int cue)
    {
        if (emitter && emitter.isActiveAndEnabled && player.combatVolume>0)
            emitter.PlayOneShot(custom?custom:tones[5+cue],player.combatVolume*.84f);
    }
    void Play(int i,AudioClip clip)
    {
        if(source && source.isActiveAndEnabled && player.combatVolume>0)
            source.PlayOneShot(clip?clip:tones[i],player.combatVolume);
    }
    // Short, original two-partial chimes and a filtered air sweep for the throw.
    static AudioClip Tone(int id)
    {
        const int sr=24000;
        float len=id==5 ? .68f : id==4 ? .52f : id==3 ? .36f : id==2 ? .25f : .16f;
        var data=new float[(int)(len*sr)];
        float phase=0,air=0;
        var rng=new System.Random(501);
        for(int i=0;i<data.Length;i++)
        {
            float t=(float)i/sr,u=t/len;
            float f=id==4?(u<.22f?659:u<.45f?831:988):id==3?520+650*u:id==2?(u<.36f?740:1109):id==1?280+360*Mathf.Exp(-35*t):660-420*u;
            if(id==5) f=440+300*u+32*Mathf.Sin(36*t);
            if(id==6) f=830-580*u;
            if(id==7) f=128+240*Mathf.Exp(-38*t);
            phase+=2*Mathf.PI*f/sr;
            air=.72f*air+.28f*((float)rng.NextDouble()*2-1);
            float wave=(id==0 || id==6) ? air*1.35f+.08f*Mathf.Sin(phase) : .39f*Mathf.Sin(phase)+.1f*Mathf.Sin(2.01f*phase);
            if(id==5) wave*=.55f;
            data[i]=wave*Mathf.Clamp01(250*t)*(1-u)*(1-u);
        }
        var clip=AudioClip.Create("Journey combat "+id,data.Length,1,sr,false);
        clip.SetData(data,0);
        return clip;
    }
    Vector2 Local(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,
            canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,out Vector2 p);
        return p;
    }
    static void Place(Graphic item,bool show,Vector2 p,float scale=1)
    {
        if(item.gameObject.activeSelf!=show) item.gameObject.SetActive(show);
        if(!show) return;
        item.rectTransform.anchoredPosition=p;
        item.rectTransform.localScale=Vector3.one*scale;
    }
    // Keep the original focused/last-hit bar. Reuse additional bars for nearby enemies.
    const int MaxNearby=12;
    readonly JourneySkeletonEnemy[] nearby=new JourneySkeletonEnemy[MaxNearby];
    readonly JourneyCombatGlyph[] bars=new JourneyCombatGlyph[MaxNearby];
    int nearbyCount;
    bool pooledBars;
    float nextScan;
    void ScanNearby(Camera cam)
    {
        if (Time.unscaledTime<nextScan) return;
        nextScan=Time.unscaledTime+.12f;
        nearbyCount=0;
        foreach (var unit in JourneySkeletonEnemy.ActiveEnemies)
        {
            if (!unit || unit.IsDead || !unit.isActiveAndEnabled || unit.playerCombat!=player ||
                (unit.HitPoint-player.HitPoint).sqrMagnitude>45f*45f) continue;
            var v=cam.WorldToViewportPoint(unit.HitPoint);
            if (v.z<=0 || v.x<0 || v.x>1 || v.y<0 || v.y>1 ||
                !player.HasClearLine(cam.transform.position,unit.HitPoint,unit.transform)) continue;
            nearby[nearbyCount++]=unit;
            if (nearbyCount==MaxNearby) break;
        }
    }
    void NearbyBars(Camera cam,JourneySkeletonEnemy primary)
    {
        for (int i=0;i<MaxNearby;i++)
        {
            var unit=i<nearbyCount ? nearby[i] : null;
            var item=bars[i];
            bool visible=unit && unit!=primary && unit.isActiveAndEnabled && !unit.IsDead;
            Vector2 pos=Vector2.zero;
            if (visible)
            {
                Vector3 sp=cam.WorldToScreenPoint(unit.HitPoint+Vector3.up*1.05f);
                visible=sp.z>0 && sp.x>=0 && sp.x<=Screen.width && sp.y>=0 && sp.y<=Screen.height;
                if (visible)
                {
                    pos=Local(sp)+Vector2.up*14;
                    pos.y=Mathf.Min(root.rect.yMax-14,pos.y);
                    if (!item)
                    {
                        item=bars[i]=Make("Nearby vitality",JourneyCombatGlyph.Shape.Bar,Gold);
                        pooledBars=true;
                    }
                    if (item.fraction!=unit.HealthFraction)
                    {
                        item.fraction=unit.HealthFraction;
                        item.SetVerticesDirty();
                    }
                }
            }
            if (item) Place(item,visible,pos,.85f);
        }
    }
    void LateUpdate()
    {
        if(!root || !player) return;
        bool needed=player.GameplayActive && (focus || manual || Time.time-lastHit<3 || Time.time-blockAt<.6f);
        bool desktop=JourneyPlatformControls.IsDesktop && player.GameplayActive && JourneyPlatformControls.CanNavigate;
        var cam=needed || desktop ? Camera.main : null;
        if (desktop && cam) ScanNearby(cam);
        else { nearbyCount=0; nextScan=0; }
        if (!needed && nearbyCount==0) cam=null;
        bool active=cam!=null;
        if(root.gameObject.activeSelf!=active) root.gameObject.SetActive(active);
        if(!active) return;
        var enemy=focus && !focus.IsDead ? focus : (Time.time-lastHit<3 ? last : null);
        Vector3 sp=enemy?cam.WorldToScreenPoint(enemy.HitPoint):Vector3.zero;
        bool show=enemy && !enemy.IsDead && sp.z>0 && sp.x>=0 && sp.x<=Screen.width && sp.y>=0 && sp.y<=Screen.height &&
            player.HasClearLine(cam.transform.position,enemy.HitPoint,enemy.transform);
        Vector2 pos=Local(sp);
        Place(ring,show && focus==enemy,pos,1+.055f*Mathf.Sin(Time.time*6));
        if(show)
        {
            float amount=enemy.HealthFraction;
            if(bar.fraction!=amount) { bar.fraction=amount; bar.SetVerticesDirty(); }
            Vector2 above=Local(cam.WorldToScreenPoint(enemy.HitPoint+Vector3.up*1.05f));
            pos.y=Mathf.Min(root.rect.yMax-14,Mathf.Max(pos.y+55,above.y+14));
        }
        Place(bar,show,pos);
        if (desktop || pooledBars) NearbyBars(cam,enemy);
        sight.color=cancel?Color.red:focus?Gold:Ice;
        Place(sight,manual,Local(cursor));
        float age=Time.time-lastHit;
        Vector3 hp=cam.WorldToScreenPoint(point);
        Vector2 at=Local(hp);
        hit.color=bonus?Gold:Color.white;
        Place(hit,hp.z>0 && age<.24f,at,1.35f-age*2);
        Place(doubleText,bonus && hp.z>0 && age<.65f,at+new Vector2(48,30+age*65));
        Vector3 gp=cam.WorldToScreenPoint(reflectAt);
        Place(guard,gp.z>0 && Time.time-blockAt<.5f,Local(gp)+Vector2.up*58,1.5f);
        float elapsed=Time.time-lootAt;
        bool loot=elapsed<1.4f;
        Vector2 row=new Vector2(0,root.rect.height*.22f+elapsed*18);
        Place(star,loot && reward.text.Length>0,row+Vector2.left*85);
        Place(reward,loot && reward.text.Length>0,row+Vector2.left*32);
        Place(ball,loot && refill.text.Length>0,row+Vector2.right*30);
        Place(refill,loot && refill.text.Length>0,row+Vector2.right*86);
    }
    void OnDisable() { if(root) root.gameObject.SetActive(false); }
    void OnDestroy()
    {
        if(player) player.onRespawn.RemoveListener(Clear);
        if(root) Destroy(root.gameObject);
        foreach(var clip in tones) if(clip) Destroy(clip);
    }
}
