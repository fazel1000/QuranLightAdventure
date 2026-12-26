using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Cameras;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A scenic, completely automatic passenger ride. It uses the same exclusive
// ride session as the existing vehicles, without taking over their scripts.
[DefaultExecutionOrder(1750), DisallowMultipleComponent]
public sealed class JourneyFlyingCarpet : MonoBehaviour
{
    [Header("Scene references")]
    public Character player;
    public JourneyMenuController menu;
    public Camera viewCamera;
    public TCamera gameCreatorCamera;
    public Transform carpetBody, dock, islandCentre, boardingPoint;
    [Tooltip("Solid when parked; automatically disabled while travelling.")]
    public BoxCollider parkingCollider;
    public JourneyWaterVolume waterVolume;
    public Behaviour[] suspendWhileRiding;
    public GameObject[] onFootUI;
    [Header("UI")]
    public Button boardButton;
    public TMP_Text boardLabel, statusLabel;
    public GameObject statusPanel;
    public Image progressFill;

    [Header("Flight route")]
    public bool routeReady;
    [Min(15f)] public float islandRadius = 45f;
    [Min(.25f)] public float hoverHeight = 0.85f;
    [Min(2f)] public float cruiseHeight = 7f;
    [Min(2f)] public float cruiseSpeed = 14f;
    [Min(.5f)] public float acceleration = 4.5f;
    [Min(.5f)] public float liftSeconds = 3.1f;
    [Min(.5f)] public float descentSeconds = 3.3f;
    [Range(.15f,1.3f)] public float maximumClimbSlope = .55f;
    [Min(1f)] public float boardingDistance = 5f;
    [Min(10f)] public float animationDistance = 55f;
    [Header("Presentation")]
    public Transform clothVisual;
    public GameObject aura;
    public ParticleSystem motes, flightTrail;
    public AudioSource windSource, cueSource;
    public AudioClip windLoop, takeoffSound, landingSound;
    [Range(0f,1f)] public float idleWindVolume = .12f, flightWindVolume = .40f, cueVolume = .55f;
    [Min(1f)] public float cameraDistance = 8.5f;
    [Min(1f)] public float cameraHeight = 3.7f;
    [Min(.05f)] public float bobAmount = .11f;

    private enum Phase { Parked, Lift, Cruise, Descend }
    private Phase phase;
    private static JourneyFlyingCarpet activeRide;
    public static bool IsRiding => activeRide != null;
    private bool occupied, focused = true, appPaused, audioPaused, visualActive;
    private Vector3 entryFeet, liftFrom, descentFrom;
    private Quaternion entryRotation, originalDockRotation;
    private bool oldCharacterEnabled, oldControl, oldJump, oldCameraEnabled, oldRootMotion;
    private float oldAnimatorSpeed, age, phaseAge, travelled, speed, pathLength, currentProgress;
    private float nextPromptCheck;
    private int pathIndex;
    private Animator passengerAnimator;
    private Terrain[] terrains;
    private readonly List<Vector3> route = new List<Vector3>(512);
    private readonly List<float> lengths = new List<float>(512);
    private readonly Dictionary<Behaviour,bool> behaviours = new Dictionary<Behaviour,bool>();
    private readonly Dictionary<Collider,bool> colliders = new Dictionary<Collider,bool>();
    private readonly Dictionary<GameObject,bool> ui = new Dictionary<GameObject,bool>();
    private readonly RaycastHit[] hits = new RaycastHit[48];
    private readonly Collider[] overlap = new Collider[32];

    private bool Gameplay => focused && !appPaused && Time.timeScale > 0f && menu && menu.IsGameplayActive;
    private bool Configured => player && carpetBody && dock && islandCentre && boardingPoint && viewCamera;
    private bool NearCarpet => Configured &&
        (player.transform.position - carpetBody.position).sqrMagnitude < boardingDistance * boardingDistance;
    private Vector3 ParkedPosition => dock.position + Vector3.up * hoverHeight;
    private bool OnFoot => Configured && Gameplay && !occupied && !JourneyRideSession.BusyFor(this) &&
        player.isActiveAndEnabled && player.Player.IsControllable && !player.IsDead &&
        !JourneyRadialMenu.IsOpen && !JourneyChestQuiz.IsBusy && !JourneyQuranReader.IsOpen &&
        !LightBrushPuzzle.IsMovementBlocked && !JourneyVoiceBoard.IsPointerCaptured && !JourneyStoneThrowController.IsMovementBlocked &&
        !JourneyPlayerCombat.IsMovementBlocked && !JourneyPlayerSwimming.IsSwimming;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { activeRide=null; }

    private void Awake()
    {
        if (!Configured) { Debug.LogError("Flying carpet: run Quran Kids > Flying Carpet > Build and Place Carpet.",this); enabled=false; return; }
        terrains = Terrain.activeTerrains;
        originalDockRotation = dock.rotation;
        carpetBody.SetPositionAndRotation(ParkedPosition,originalDockRotation);
        ConfigureParkingCollider();
        SetPrompt(false); ShowStatus(false);
        if (windSource) { windSource.playOnAwake=false; windSource.loop=true; windSource.clip=windLoop; }
        if (cueSource) { cueSource.playOnAwake=false; cueSource.loop=false; }
        visualActive=true;SetEffects(false);
    }

    private void OnEnable()
    {
        if (boardButton) boardButton.onClick.AddListener(Board);
        JourneyLocalization.Changed += RefreshLabels;
        RefreshLabels();
    }
    private void RefreshLabels()
    {
        JourneyLocalizedText.Write(boardLabel,JourneyLocalization.Choose("سوار قالیچه شو","Ride the carpet","اركب البساط"));
        string title = phase==Phase.Lift ? JourneyLocalization.Choose("پرواز آغاز می‌شود","Taking off","بدء الرحلة") :
            phase==Phase.Descend || currentProgress>.70f ? JourneyLocalization.Choose("بازگشت به ساحل","Returning to shore","العودة إلى الشاطئ") :
            JourneyLocalization.Choose("سفر به جزیره","Island adventure","رحلة إلى الجزيرة");
        JourneyLocalizedText.Write(statusLabel,title);
    }

    private void Update()
    {
        if (!Configured) return;
        bool gameplay=Gameplay;
        if (occupied)
        {
            SetPrompt(false); ShowStatus(gameplay);
            SetEffects(true);
            PauseAudio(!gameplay);
            if (!gameplay) return;
            float dt=Mathf.Min(Time.deltaTime,.1f);
            age+=dt; phaseAge+=dt;
            if (phase==Phase.Lift)
            {
                float p=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(phaseAge/Mathf.Max(.5f,liftSeconds)));
                Vector3 target=route[0];
                carpetBody.position=Vector3.Lerp(liftFrom,target,p);
                TurnTowards(route[1]-route[0],dt,50f);
                if (p>=1f) { phase=Phase.Cruise; phaseAge=0f; RefreshLabels(); }
            }
            else if (phase==Phase.Cruise)
            {
                float remaining=Mathf.Max(0f,pathLength-travelled);
                float target=Mathf.Min(cruiseSpeed,Mathf.Sqrt(2f*Mathf.Max(.1f,acceleration)*remaining));
                speed=Mathf.MoveTowards(speed,target,acceleration*dt);
                // Avoid asymptotic stopping a few centimetres short of the dock.
                travelled=Mathf.Min(pathLength,travelled+Mathf.Max(.25f,speed)*dt);
                Vector3 pos=PointAt(travelled);
                Vector3 ahead=PointAt(Mathf.Min(pathLength,travelled+4f));
                if ((ahead-pos).sqrMagnitude<.001f) ahead=pos+(route[route.Count-1]-route[route.Count-2]);
                TurnTowards(ahead-pos,dt,65f);
                carpetBody.position=pos+Vector3.up*Mathf.Sin(age*1.6f)*bobAmount*.55f;
                float before=currentProgress;
                currentProgress=travelled/Mathf.Max(1f,pathLength);
                if (before<=.70f && currentProgress>.70f) RefreshLabels();
                if (travelled>=pathLength-.05f)
                { phase=Phase.Descend; phaseAge=0f; descentFrom=carpetBody.position; RefreshLabels(); PlayCue(landingSound); }
            }
            else if (phase==Phase.Descend)
            {
                float p=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(phaseAge/Mathf.Max(.5f,descentSeconds)));
                carpetBody.position=Vector3.Lerp(descentFrom,ParkedPosition,p);
                carpetBody.rotation=Quaternion.Slerp(carpetBody.rotation,originalDockRotation,1f-Mathf.Exp(-3f*dt));
                if (p>=1f) { Disembark(true); return; }
            }
            if (progressFill) progressFill.fillAmount=phase==Phase.Lift?0f:phase==Phase.Descend?1f:currentProgress;
            UpdateStyle(dt,true);
            return;
        }
        bool nearby=(player.transform.position-dock.position).sqrMagnitude <= animationDistance*animationDistance;
        bool active=nearby && gameplay;
        SetEffects(active); PauseAudio(!active);
        if (Time.unscaledTime>=nextPromptCheck)
        {
            nextPromptCheck=Time.unscaledTime+.15f;
            SetPrompt(routeReady && OnFoot && NearCarpet);
        }
        if (!active) return;
        age+=Time.deltaTime;
        carpetBody.position=ParkedPosition+Vector3.up*(Mathf.Sin(age*1.65f)*bobAmount);
        carpetBody.rotation=originalDockRotation*Quaternion.Euler(0f,Mathf.Sin(age*.55f)*1.6f,0f);
        UpdateStyle(Time.deltaTime,false);
    }

    private void LateUpdate()
    {
        if (!occupied || !player || !carpetBody) return;
        // GC's character root is at capsule centre. Keep the actual feet above
        // the cloth while retaining every visible model, outfit and equipment.
        Vector3 feet=carpetBody.position+Vector3.up*.10f;
        player.transform.SetPositionAndRotation(feet+Vector3.up*(player.Motion.Height*.5f),
            Quaternion.Euler(0f,carpetBody.eulerAngles.y,0f));
        if (Gameplay) FollowCamera(false);
    }

    public void Board()
    {
        if (!routeReady || !OnFoot || !NearCarpet) return;
        if (!player.Driver.IsGrounded) return;
        if (!FindSafeExit(out _)) { Debug.LogWarning("Carpet dock has no clear dry boarding position.",this); return; }
        if (!BuildRoute()) { Debug.LogWarning("Carpet route cannot be verified. Check the Island Centre, water and terrain.",this); return; }
        if (!JourneyRideSession.TryAcquire(this, carpetBody)) return;
        occupied=true; activeRide=this; entryFeet=player.Feet; entryRotation=player.transform.rotation;
        if (parkingCollider) parkingCollider.enabled = false;
        oldCharacterEnabled=player.enabled; oldControl=player.Player.IsControllable; oldJump=player.Motion.CanJump;
        oldCameraEnabled=gameCreatorCamera && gameCreatorCamera.enabled;
        behaviours.Clear(); colliders.Clear(); ui.Clear();
        player.Motion.StopToDirection(1); player.Driver.ResetVerticalVelocity();
        var stone=player.GetComponent<JourneyStoneThrowController>();
        if (stone) stone.CancelForRespawn();
        if (suspendWhileRiding!=null) foreach (var item in suspendWhileRiding) Suspend(item);
        var combat=player.GetComponent<JourneyPlayerCombat>(); if (combat) Suspend(combat);
        var swim=player.GetComponent<JourneyPlayerSwimming>(); if (swim) { swim.ResetForRespawn(); Suspend(swim); }
        var jump=player.GetComponent<JourneyChargedJump>(); if (jump) Suspend(jump);
        passengerAnimator=player.Animim.Animator;
        if (passengerAnimator)
        {
            oldRootMotion=passengerAnimator.applyRootMotion; oldAnimatorSpeed=passengerAnimator.speed;
            passengerAnimator.applyRootMotion=false; passengerAnimator.speed=1f;
            // The existing GC humanoid controller uses these float parameters.
            foreach (var p in passengerAnimator.parameters)
                if (p.type==AnimatorControllerParameterType.Float)
                {
                    if (p.name=="Grounded") passengerAnimator.SetFloat(p.nameHash,1f);
                    else if (p.name.StartsWith("Speed") || p.name.StartsWith("Intent") || p.name=="Pivot")
                        passengerAnimator.SetFloat(p.nameHash,0f);
                }
        }
        foreach (var c in player.GetComponentsInChildren<Collider>(true))
        { colliders[c]=c.enabled; c.enabled=false; }
        if (onFootUI!=null)
            foreach (var item in onFootUI)
                if (item && !ui.ContainsKey(item) && !transform.IsChildOf(item.transform) &&
                    !menu.transform.IsChildOf(item.transform))
                { ui[item]=item.activeSelf; item.SetActive(false); }
        player.Player.IsControllable=false; player.Motion.CanJump=false;
        player.enabled=false;
        if (gameCreatorCamera) gameCreatorCamera.enabled=false;
        RightScreenDragArea.ClearInput(); RightScreenDragArea.Capture(this);
        JourneyMovementSettings.RefreshPuzzleInput();
        phase=Phase.Lift; phaseAge=0f; travelled=speed=currentProgress=0f; pathIndex=0;
        liftFrom=carpetBody.position;
        SetPrompt(false); ShowStatus(true); RefreshLabels();
        SetEffects(true); PauseAudio(false); PlayCue(takeoffSound);
        FollowCamera(true);
    }

    private void Suspend(Behaviour item)
    {
        if (!item || item==this || item==player || item==menu || item==gameCreatorCamera ||
            item is Animator || item is JourneyMovementSettings || item is RightScreenDragArea ||
            item is JourneySkeletonEnemy || item is JourneyRiderGuard || behaviours.ContainsKey(item)) return;
        behaviours[item]=item.enabled; item.enabled=false;
    }

    private void Disembark(bool completed)
    {
        if (!occupied) return;
        Vector3 feet=entryFeet;
        Quaternion rotation=entryRotation;
        if (completed && FindSafeExit(out Vector3 exit)) { feet=exit; rotation=originalDockRotation; }
        occupied=false; if (activeRide==this) activeRide=null;
        JourneyRideSession.Release(this); RightScreenDragArea.Release(this); RightScreenDragArea.ClearInput();
        if (player)
        {
            player.Driver.SetPosition(feet); player.Driver.SetRotation(rotation);
            player.Driver.ResetVerticalVelocity();
            player.Motion.CanJump=oldJump;
            player.enabled=oldCharacterEnabled;
            player.Player.IsControllable=oldControl && (!menu || menu.IsGameplayActive);
            if (passengerAnimator)
            { passengerAnimator.applyRootMotion=oldRootMotion; passengerAnimator.speed=oldAnimatorSpeed; }
        }
        foreach (var item in colliders) if (item.Key) item.Key.enabled=item.Value;
        foreach (var item in behaviours) if (item.Key) item.Key.enabled=item.Value;
        foreach (var item in ui) if (item.Key) item.Key.SetActive(item.Value);
        behaviours.Clear(); colliders.Clear(); ui.Clear();
        if (gameCreatorCamera)
        {
            gameCreatorCamera.enabled=oldCameraEnabled;
            if (oldCameraEnabled)
            {
                if (gameCreatorCamera.Transition.CurrentShotCamera!=null)
                    gameCreatorCamera.Transition.CurrentShotCamera.OnEnableShot(gameCreatorCamera);
                gameCreatorCamera.Sync();
            }
        }
        carpetBody.SetPositionAndRotation(ParkedPosition,originalDockRotation);
        if (parkingCollider) parkingCollider.enabled = true;
        phase=Phase.Parked; speed=0f; currentProgress=0f;
        ShowStatus(false); SetPrompt(false);
        JourneyMovementSettings.RefreshPuzzleInput();
        if (!completed && cueSource) cueSource.Stop();
    }

    private void TurnTowards(Vector3 direction,float dt,float rate)
    {
        direction.y=0f;
        if (direction.sqrMagnitude>.001f)
            carpetBody.rotation=Quaternion.RotateTowards(carpetBody.rotation,Quaternion.LookRotation(direction),dt*rate);
    }

    private void FollowCamera(bool snap)
    {
        Vector3 target=carpetBody.position+Vector3.up*1.1f;
        Vector3 desired=target-carpetBody.forward*cameraDistance+Vector3.up*cameraHeight+carpetBody.right*.65f;
        Vector3 ray=desired-target;
        float length=ray.magnitude;
        if (length>.1f)
        {
            int n=Physics.SphereCastNonAlloc(target,.25f,ray/length,hits,length,~0,QueryTriggerInteraction.Ignore);
            float nearest=length;
            for (int i=0;i<n;i++)
                if (hits[i].collider && !hits[i].transform.IsChildOf(transform) &&
                    !hits[i].transform.IsChildOf(player.transform))
                    nearest=Mathf.Min(nearest,Mathf.Max(1.0f,hits[i].distance-.2f));
            desired=target+ray/length*nearest;
        }
        float blend=snap?1f:1f-Mathf.Exp(-5.5f*Time.deltaTime);
        viewCamera.transform.position=Vector3.Lerp(viewCamera.transform.position,desired,blend);
        Vector3 look=target-viewCamera.transform.position;
        if (look.sqrMagnitude>.001f)
            viewCamera.transform.rotation=Quaternion.Slerp(viewCamera.transform.rotation,Quaternion.LookRotation(look,Vector3.up),blend);
    }

    private bool FindSafeExit(out Vector3 result)
    {
        result=boardingPoint.position;
        float radius=Mathf.Max(.22f,player.Motion.Radius);
        float height=Mathf.Max(radius*2,player.Motion.Height);
        for (int i=0;i<17;i++)
        {
            Vector3 p=boardingPoint.position;
            if (i>0) p+=Quaternion.Euler(0,(i-1)*45f,0)*Vector3.forward*(i<=8?1.4f:2.8f);
            if (!TerrainAt(p,out float floor)) continue;
            p.y=floor+.07f;
            // Never dismount inside the solid box that is about to re-enable.
            Vector3 local = Quaternion.Inverse(dock.rotation) * (p - dock.position);
            Vector3 half = parkingCollider ? parkingCollider.size * .5f : new Vector3(1.55f,.22f,2.48f);
            if (Mathf.Abs(local.x) < half.x+radius+.1f && Mathf.Abs(local.z) < half.z+radius+.1f) continue;
            if (IsWet(p) || JourneyPitHazard.FindBlocking(p,gameObject.scene)) continue;
            int n=Physics.RaycastNonAlloc(p+Vector3.up*2f,Vector3.down,hits,3f,~0,QueryTriggerInteraction.Ignore);
            bool supported=false;
            for (int j=0;j<n;j++)
                if (hits[j].collider is TerrainCollider && hits[j].normal.y>.78f && Mathf.Abs(hits[j].point.y-floor)<.3f)
                    supported=true;
            if (!supported || n==hits.Length) continue;
            int count=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*(radius+.08f),
                p+Vector3.up*Mathf.Max(radius+.08f,height-radius),radius,overlap,~0,QueryTriggerInteraction.Ignore);
            if (count==overlap.Length) continue;
            bool blocked=false;
            for (int j=0;j<count;j++)
                if (overlap[j] && !overlap[j].transform.IsChildOf(player.transform) && !overlap[j].transform.IsChildOf(transform))
                { blocked=true; break; }
            if (!blocked) { result=p; return true; }
        }
        return false;
    }

    private bool IsWet(Vector3 p)
    {
        return waterVolume && waterVolume.IsUsable && waterVolume.ContainsHorizontal(p) && p.y<waterVolume.SurfaceY+.03f;
    }
    private bool TerrainAt(Vector3 p,out float height)
    {
        height=float.NegativeInfinity;
        if (terrains==null) terrains=Terrain.activeTerrains;
        foreach (var terrain in terrains)
        {
            if (!terrain || !terrain.terrainData || terrain.gameObject.scene!=gameObject.scene) continue;
            Vector3 o=terrain.transform.position,s=terrain.terrainData.size;
            if (p.x<o.x || p.z<o.z || p.x>o.x+s.x || p.z>o.z+s.z) continue;
            height=Mathf.Max(height,terrain.SampleHeight(p)+o.y);
        }
        return !float.IsNegativeInfinity(height);
    }

    // Height profile checks the actual Terrain, sea, and solid obstacles once
    // at boarding. Clearance is propagated ahead and behind for gradual climbs.
    private bool SurfaceAt(Vector3 p,out float y)
    {
        bool ground=TerrainAt(p,out y);
        if (waterVolume && waterVolume.IsUsable && waterVolume.ContainsHorizontal(p))
        { y=Mathf.Max(y,waterVolume.SurfaceY); ground=true; }
        if (!ground) return false;
        float origin=y+70f;
        for (int k=0;k<5;k++)
        {
            Vector3 probe=p;
            if (k==1) probe.x+=1.8f; if (k==2) probe.x-=1.8f;
            if (k==3) probe.z+=2.4f; if (k==4) probe.z-=2.4f;
            probe.y=origin;
            int n=Physics.RaycastNonAlloc(probe,Vector3.down,hits,125f,~0,QueryTriggerInteraction.Ignore);
            if (n==hits.Length) return false;
            for (int j=0;j<n;j++)
            {
                var hit=hits[j];
                if (hit.collider && !hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(player.transform))
                    y=Mathf.Max(y,hit.point.y);
            }
        }
        return true;
    }

    private static Vector3 Flat(Vector3 p) { p.y=0f; return p; }
    private bool BuildRoute()
    {
        route.Clear(); lengths.Clear(); pathLength=0f;
        Vector3 start=Flat(dock.position), center=Flat(islandCentre.position);
        Vector3 outward=start-center;
        float radius=Mathf.Max(15f,islandRadius);
        if (outward.magnitude<radius+15f) return false;
        outward.Normalize();
        Vector3 tangent=Vector3.Cross(Vector3.up,outward);
        Vector3 entry=center+outward*radius;
        var controls=new List<Vector3>(20) { start, Vector3.Lerp(start,entry,.55f),
            entry-tangent*Mathf.Min(radius*.42f,32f), entry };
        for (int i=1;i<=12;i++) controls.Add(center+Quaternion.Euler(0,i*30f,0)*outward*radius);
        controls.Add(entry+tangent*Mathf.Min(radius*.42f,32f));
        controls.Add(Vector3.Lerp(start,entry,.50f)+tangent*Mathf.Min(12f,radius*.2f));
        controls.Add(start);
        for (int i=0;i<controls.Count-1;i++)
        {
            Vector3 a=controls[Mathf.Max(0,i-1)], b=controls[i], c=controls[i+1], d=controls[Mathf.Min(controls.Count-1,i+2)];
            int steps=Mathf.Max(4,Mathf.CeilToInt(Vector3.Distance(b,c)/3.2f));
            for (int j=0;j<steps;j++)
            {
                Vector3 p=Catmull(a,b,c,d,j/(float)steps);
                if (!SurfaceAt(p,out float y)) return false;
                p.y=y+cruiseHeight;
                Append(p);
            }
        }
        if (!SurfaceAt(start,out float lastY)) return false;
        start.y=lastY+cruiseHeight; Append(start);
        if (route.Count<4 || pathLength<30f) return false;
        float slope=Mathf.Max(.1f,maximumClimbSlope);
        for (int i=1;i<route.Count;i++)
        {
            Vector3 p=route[i]; p.y=Mathf.Max(p.y,route[i-1].y-slope*(lengths[i]-lengths[i-1])); route[i]=p;
        }
        for (int i=route.Count-2;i>=0;i--)
        {
            Vector3 p=route[i]; p.y=Mathf.Max(p.y,route[i+1].y-slope*(lengths[i+1]-lengths[i])); route[i]=p;
        }
        return true;
    }
    private static Vector3 Catmull(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t) =>
        .5f*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*(t*t)+(-a+3*b-3*c+d)*(t*t*t));
    private void Append(Vector3 p)
    {
        if (route.Count>0)
        {
            float dist=Vector3.Distance(Flat(p),Flat(route[route.Count-1]));
            if (dist<.03f) return;
            pathLength+=dist;
        }
        route.Add(p); lengths.Add(pathLength);
    }
    private Vector3 PointAt(float distance)
    {
        int i=Mathf.Clamp(pathIndex,0,route.Count-2);
        while (i<route.Count-2 && lengths[i+1]<distance) i++;
        while (i>0 && lengths[i]>distance) i--;
        pathIndex=i;
        float t=Mathf.InverseLerp(lengths[i],lengths[i+1],distance);
        return Vector3.Lerp(route[i],route[i+1],t);
    }

    // Also called at runtime so previously saved rides work without
    // rebuilding their authored island/dock markers or audio references.
    public void ConfigureParkingCollider()
    {
        if (!carpetBody) return;
        if (!parkingCollider) parkingCollider = carpetBody.GetComponent<BoxCollider>();
        if (!parkingCollider) parkingCollider = carpetBody.gameObject.AddComponent<BoxCollider>();
        parkingCollider.center = Vector3.zero;
        parkingCollider.size = new Vector3(3.10f,.44f,4.96f);
        parkingCollider.isTrigger = false;
        parkingCollider.enabled = !occupied;
    }

    private void SetPrompt(bool value) { if (boardButton && boardButton.gameObject.activeSelf!=value) boardButton.gameObject.SetActive(value); }
    private void ShowStatus(bool value) { if (statusPanel && statusPanel.activeSelf!=value) statusPanel.SetActive(value); }
    private void SetEffects(bool value)
    {
        if (visualActive==value) return;
        visualActive=value;
        if (aura) aura.SetActive(value);
        if (motes) { if (value) motes.Play(); else motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear); }
        if (!value && flightTrail) flightTrail.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        if (windSource)
        {
            if (value && windLoop && !windSource.isPlaying) { windSource.clip=windLoop; windSource.Play(); }
            else if (!value) windSource.Stop();
        }
    }
    private void PauseAudio(bool pause)
    {
        if (audioPaused==pause) return;
        audioPaused=pause;
        if (windSource) { if (pause) windSource.Pause(); else windSource.UnPause(); }
        if (cueSource) { if (pause) cueSource.Pause(); else cueSource.UnPause(); }
        if (motes && occupied) { if (pause) motes.Pause(); else if (visualActive) motes.Play(); }
        if (flightTrail && occupied) { if (pause) flightTrail.Pause(); else if (phase==Phase.Cruise) flightTrail.Play(); }
    }
    private void PlayCue(AudioClip clip)
    { if (clip && cueSource) cueSource.PlayOneShot(clip,cueVolume); }
    private void UpdateStyle(float dt,bool riding)
    {
        float travel=riding && phase==Phase.Cruise?Mathf.Clamp01(speed/Mathf.Max(.1f,cruiseSpeed)):0f;
        if (clothVisual)
            clothVisual.localRotation=Quaternion.Slerp(clothVisual.localRotation,
                Quaternion.Euler(Mathf.Sin(age*1.35f)*1.5f,0f,Mathf.Sin(age*.92f)*2.0f),1f-Mathf.Exp(-3f*dt));
        if (windSource) windSource.volume=Mathf.Lerp(windSource.volume,Mathf.Lerp(idleWindVolume,flightWindVolume,riding?.35f+travel*.65f:0f),1f-Mathf.Exp(-2.5f*dt));
        if (flightTrail)
        {
            if (travel>.05f && !flightTrail.isPlaying) flightTrail.Play();
            else if (travel<=.05f && flightTrail.isPlaying) flightTrail.Stop(true,ParticleSystemStopBehavior.StopEmitting);
        }
    }
    private void OnApplicationFocus(bool value) { focused=value; }
    private void OnApplicationPause(bool value) { appPaused=value; }
    private void OnDisable()
    {
        if (boardButton) boardButton.onClick.RemoveListener(Board);
        JourneyLocalization.Changed-=RefreshLabels;
        if (occupied && player && dock && carpetBody) Disembark(false);
        if (activeRide==this) activeRide=null;
        JourneyRideSession.Release(this); RightScreenDragArea.Release(this);
        SetPrompt(false); ShowStatus(false); SetEffects(false);
        if (windSource) windSource.Stop(); if (cueSource) cueSource.Stop();
    }
    private void OnDrawGizmosSelected()
    {
        if (!dock || !islandCentre) return;
        Gizmos.color=new Color(.95f,.66f,.23f,.9f);
        Vector3 center=islandCentre.position;
        Vector3 prev=center+Vector3.forward*islandRadius;
        for (int i=1;i<=64;i++) { Vector3 next=center+Quaternion.Euler(0,i*360f/64f,0)*Vector3.forward*islandRadius; Gizmos.DrawLine(prev,next); prev=next; }
        Vector3 near=Flat(dock.position-center).normalized*islandRadius+center;
        Gizmos.DrawLine(dock.position,near);
        if (Application.isPlaying) for (int i=1;i<route.Count;i++) Gizmos.DrawLine(route[i-1],route[i]);
    }
}
