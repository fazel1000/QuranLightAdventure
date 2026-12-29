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
    private Quaternion entryRotation, originalDockRotation, liftRotation, descentRotation;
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

    // The artist places the body. Dock and exit follow its rigid transform.
    public void SyncDockFromBody()
    {
        Vector3 offset = Quaternion.Inverse(dock.rotation) * (boardingPoint.position - dock.position);
        // Keep a hand-placed exit if it was already moved next to the new body.
        bool placed = Flat(dock.position - carpetBody.position).sqrMagnitude > boardingDistance * boardingDistance &&
            Flat(boardingPoint.position - carpetBody.position).sqrMagnitude <= boardingDistance * boardingDistance;
        dock.SetPositionAndRotation(carpetBody.position - Vector3.up * hoverHeight, carpetBody.rotation);
        if (!placed)
        {
            if (Flat(offset).sqrMagnitude > boardingDistance * boardingDistance)
                offset = Vector3.right * 3.6f;
            boardingPoint.position = dock.position + dock.rotation * offset;
        }
    }

    private TMP_Text cancelLabel;
    private void CreateCancelButton()
    {
        if (!boardButton || !boardLabel || !statusPanel) return;
        // Share the existing HUD style and lifecycle, including pause and localization.
        var cancel = Instantiate(boardButton, statusPanel.transform, false);
        cancel.name = "Cancel flight";
        var rect = (RectTransform)cancel.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, rect.rect.height * .5f + 12f);
        cancelLabel = cancel.GetComponentInChildren<TMP_Text>(true);
        cancel.onClick = new Button.ButtonClickedEvent();
        cancel.onClick.AddListener(CancelFlight);
        cancel.gameObject.SetActive(true);
    }

    public void CancelFlight()
    {
        if (occupied && Gameplay) Disembark(true);
    }

    private void Awake()
    {
        if (!Configured) { Debug.LogError("Flying carpet: run Quran Kids > Flying Carpet > Build and Place Carpet.",this); enabled=false; return; }
        terrains = Terrain.activeTerrains;
        SyncDockFromBody();
        originalDockRotation = dock.rotation;
        ConfigureParkingCollider();
        SetPrompt(false); ShowStatus(false);
        CreateCancelButton();
        StopRideAudio();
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
        if (cancelLabel) JourneyLocalizedText.Write(cancelLabel,
            JourneyLocalization.Choose("لغو پرواز", "Cancel flight", "إلغاء الرحلة"));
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
                carpetBody.rotation=Quaternion.Slerp(liftRotation, Quaternion.LookRotation(Flat(route[1]-route[0])), p);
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
                { phase=Phase.Descend; phaseAge=0f; descentFrom=carpetBody.position; descentRotation=carpetBody.rotation; RefreshLabels(); PlayCue(landingSound); }
            }
            else if (phase==Phase.Descend)
            {
                float p=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(phaseAge/Mathf.Max(.5f,descentSeconds)));
                carpetBody.position=Vector3.Lerp(descentFrom,ParkedPosition,p);
                carpetBody.rotation=Quaternion.Slerp(descentRotation,originalDockRotation,p);
                if (p>=1f) { Disembark(true); return; }
            }
            if (progressFill) progressFill.fillAmount=phase==Phase.Lift?0f:phase==Phase.Descend?1f:currentProgress;
            UpdateStyle(dt,true);
            return;
        }
        float distanceSquared = (player.transform.position - dock.position).sqrMagnitude;
        if (routeReady && gameplay && distanceSquared <= 90f * 90f && !JourneyRideSession.IsOccupied)
            PrepareFlight();
        else if (!routeReady || distanceSquared > 110f * 110f) ResetProfile();
        float visualRange = JourneyGraphicsSettings.Limit(animationDistance, 25f);
        bool nearby = distanceSquared <= visualRange * visualRange;
        bool active=nearby && gameplay;
        SetEffects(active);
        if (Time.unscaledTime>=nextPromptCheck)
        {
            nextPromptCheck=Time.unscaledTime+.15f;
            SetPrompt(routeReady && profileReady && OnFoot && NearCarpet);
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
        if (!profileReady || ProfileChanged() || !player.Driver.IsGrounded) return;
        if (!FindSafeExit(out _)) { Debug.LogWarning("Carpet dock has no clear dry boarding position.",this); return; }
        if (!JourneyRideSession.TryAcquire(this, carpetBody)) return;
        profileReady = false; // Re-sample the world on the next visit after disembarking.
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
        liftFrom=carpetBody.position; liftRotation=carpetBody.rotation;
        SetPrompt(false); ShowStatus(true); RefreshLabels();
        SetEffects(true);
        if (windSource && windLoop) { windSource.volume=0f; windSource.Play(); }
        PlayCue(takeoffSound);
        FollowCamera(true);
    }

    private void Suspend(Behaviour item)
    {
        if (!item || item==this || item==player || item==menu || item==gameCreatorCamera ||
            item is Animator || item is JourneyMovementSettings || item is RightScreenDragArea ||
            item is JourneySkeletonEnemy || item is JourneyRiderGuard || behaviours.ContainsKey(item)) return;
        behaviours[item]=item.enabled; item.enabled=false;
    }

    private void Disembark(bool useDockExit)
    {
        if (!occupied) return;
        Vector3 feet=entryFeet;
        Quaternion rotation=entryRotation;
        if (useDockExit && FindSafeExit(out Vector3 exit)) { feet=exit; rotation=originalDockRotation; }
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
        StopRideAudio();
        if (flightTrail) flightTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void TurnTowards(Vector3 direction,float dt,float rate)
    {
        direction.y=0f;
        if (direction.sqrMagnitude>.001f)
            carpetBody.rotation=Quaternion.RotateTowards(carpetBody.rotation,Quaternion.LookRotation(direction),dt*rate);
    }

    private Vector2 desktopOrbit;
    private void FollowCamera(bool snap)
    {
        Vector3 target=carpetBody.position+Vector3.up*1.1f;
        Vector3 desired=target-carpetBody.forward*cameraDistance+Vector3.up*cameraHeight+carpetBody.right*.65f;
        Vector3 ray=JourneyPlatformControls.Orbit(desired-target,ref desktopOrbit,snap);
        desired=target+ray;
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
        for (int i=0;i<33;i++)
        {
            Vector3 p=boardingPoint.position;
            if (i>16) p=dock.position+Quaternion.Euler(0,(i-17)*22.5f,0)*Vector3.forward*3.7f;
            else if (i>0) p+=Quaternion.Euler(0,(i-1)*45f,0)*Vector3.forward*(i<=8?1.4f:2.8f);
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

    // Build only the horizontal path once, then probe actual terrain, water and
    // obstacles in bounded batches. Boarding can never use a partial profile.
    private const int PointsPerFrame = 10;
    private int probeIndex;
    private bool planning, profileReady;
    private float retryAt, plannedRadius, plannedHeight, plannedSlope, plannedWater;
    private Vector3 plannedDock, plannedCentre;
    private float WaterLevel => waterVolume && waterVolume.IsUsable ? waterVolume.SurfaceY : float.MinValue;

    private bool ProfileChanged() =>
        dock.position != plannedDock || islandCentre.position != plannedCentre ||
        islandRadius != plannedRadius || cruiseHeight != plannedHeight ||
        maximumClimbSlope != plannedSlope || Mathf.Abs(WaterLevel - plannedWater) > .1f;

    private void ResetProfile()
    {
        probeIndex = 0;
        profileReady = false;
        retryAt = 0f;
    }

    private void RejectProfile()
    {
        ResetProfile();
        retryAt = Time.unscaledTime + 5f;
        Debug.LogWarning("Carpet path unavailable. Check terrain, water and route markers.", this);
    }

    private void PrepareFlight()
    {
        if ((profileReady || probeIndex > 0) && ProfileChanged()) ResetProfile();
        if (profileReady || Time.unscaledTime < retryAt) return;
        if (probeIndex == 0)
        {
            terrains = Terrain.activeTerrains;
            plannedDock = dock.position;
            plannedCentre = islandCentre.position;
            plannedRadius = islandRadius;
            plannedHeight = cruiseHeight;
            plannedSlope = maximumClimbSlope;
            plannedWater = WaterLevel;
            planning = true;
            bool valid;
            try { valid = BuildRoute(); }
            finally { planning = false; }
            if (!valid) { RejectProfile(); return; }
        }
        int stop = Mathf.Min(route.Count, probeIndex + PointsPerFrame);
        double deadline = Time.realtimeSinceStartupAsDouble + .0008;
        while (probeIndex < stop)
        {
            Vector3 point = route[probeIndex];
            if (!SurfaceAt(point, out float ground)) { RejectProfile(); return; }
            point.y = ground + cruiseHeight;
            if (!float.IsFinite(point.y)) { RejectProfile(); return; }
            route[probeIndex++] = point;
            if (Time.realtimeSinceStartupAsDouble >= deadline) break;
        }
        if (probeIndex < route.Count) return;
        if (!SmoothProfile()) { RejectProfile(); return; }
        profileReady = true;
        probeIndex = 0;
        nextPromptCheck = 0f;
    }

    private bool SurfaceAt(Vector3 p,out float y)
    {
        // The layout pass only uses XZ distances. Defer all physics to PrepareFlight.
        if (planning) { y = 0f; return true; }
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
        float distance = outward.magnitude;
        if (distance < radius + 15f) return false;
        outward.Normalize();
        // Tangent legs meet the circle with identical headings. The extra
        // revolution guarantees a full tour before taking the return tangent.
        float angle = Mathf.Acos(radius / distance);
        float sweep = 4f * Mathf.PI - 2f * angle;
        float leg = Mathf.Sqrt(distance * distance - radius * radius);
        Vector3 Orbit(float radians) =>
            center + Quaternion.AngleAxis(radians * Mathf.Rad2Deg, Vector3.up) * outward * radius;
        Vector3 entry = Orbit(angle), exit = Orbit(angle + sweep);
        int straightSteps = Mathf.CeilToInt(leg / 3f);
        int arcSteps = Mathf.CeilToInt(sweep * radius / 2f);
        for (int i = 0; i < straightSteps; i++)
            if (!AppendSurface(Vector3.Lerp(start, entry, (float)i / straightSteps))) return false;
        for (int i = 0; i <= arcSteps; i++)
            if (!AppendSurface(Orbit(angle + sweep * i / arcSteps))) return false;
        for (int i = 1; i <= straightSteps; i++)
            if (!AppendSurface(Vector3.Lerp(exit, start, (float)i / straightSteps))) return false;
        if (route.Count<4 || pathLength<30f) return false;
        return true;
    }

    private bool SmoothProfile()
    {
        // Reject invalid heights before making the route available.
        float slope = Mathf.Max(.1f, maximumClimbSlope);
        if (!float.IsFinite(pathLength) || !float.IsFinite(slope)) return false;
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
    private bool AppendSurface(Vector3 point)
    {
        if (!SurfaceAt(point, out float y)) return false;
        point.y = y + cruiseHeight;
        Append(point);
        return true;
    }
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
    }
    private void StopRideAudio()
    {
        if (windSource) windSource.Stop();
        if (cueSource) cueSource.Stop();
        audioPaused=false;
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
        if (riding && windSource) windSource.volume=Mathf.Lerp(windSource.volume,Mathf.Lerp(idleWindVolume,flightWindVolume,.35f+travel*.65f),1f-Mathf.Exp(-2.5f*dt));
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
        ResetProfile();
        if (boardButton) boardButton.onClick.RemoveListener(Board);
        JourneyLocalization.Changed-=RefreshLabels;
        if (occupied && player && dock && carpetBody) Disembark(false);
        if (activeRide==this) activeRide=null;
        JourneyRideSession.Release(this); RightScreenDragArea.Release(this);
        SetPrompt(false); ShowStatus(false); SetEffects(false);
        StopRideAudio();
    }
    private void OnDrawGizmosSelected()
    {
        if (!dock || !islandCentre) return;
        Gizmos.color=new Color(.95f,.66f,.23f,.9f);
        Vector3 center=islandCentre.position;
        Vector3 prev=center+Vector3.forward*islandRadius;
        for (int i=1;i<=64;i++) { Vector3 next=center+Quaternion.Euler(0,i*360f/64f,0)*Vector3.forward*islandRadius; Gizmos.DrawLine(prev,next); prev=next; }
        Vector3 origin = !Application.isPlaying && carpetBody ? carpetBody.position : dock.position;
        Vector3 radial = Flat(origin-center);
        if (radial.magnitude > islandRadius)
        {
            float angle = Mathf.Acos(islandRadius / radial.magnitude) * Mathf.Rad2Deg;
            Gizmos.DrawLine(origin,center+Quaternion.AngleAxis(angle,Vector3.up)*radial.normalized*islandRadius);
            Gizmos.DrawLine(origin,center+Quaternion.AngleAxis(-angle,Vector3.up)*radial.normalized*islandRadius);
        }
        if (Application.isPlaying) for (int i=1;i<route.Count;i++) Gizmos.DrawLine(route[i-1],route[i]);
    }
}
