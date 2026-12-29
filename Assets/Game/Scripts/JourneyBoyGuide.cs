using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Independent scene NPC. The shared Character Animator Controller and the Old Man
// remain unchanged. All world movement is controlled here to keep the boy local.
[DisallowMultipleComponent, RequireComponent(typeof(Animator))]
public sealed class JourneyBoyGuide : MonoBehaviour
{
    [Header("Scene references")]
    public Transform player;
    public JourneyMenuController menu;
    public Camera interactionCamera;
    public Animator boyAnimator;
    public AudioSource voiceSource;

    [Header("Distances (metres)")]
    [Min(1f)] public float animationDistance = 50f;
    [Min(.5f)] public float wanderRadius = 20f;
    [Min(.5f)] public float tapDistance = 8f;
    [Min(.5f)] public float resumeDistance = 10f;

    [Header("Natural movement")]
    [Min(.1f)] public float walkSpeed = .95f;
    [Min(.1f)] public float slowRunSpeed = 1.85f;
    [Tooltip("Only distance travelled changes. Animator playback stays at 1. For the current Scale use 1.70.")]
    [Min(.1f)] public float movementMultiplier = 1.70f;
    [Min(1f)] public float turnSpeed = 210f;
    [Min(.01f)] public float accelerationSeconds = .23f;
    public Vector2 walkSeconds = new Vector2(4.5f, 8.5f);
    public Vector2 slowRunSeconds = new Vector2(2f, 4f);
    public Vector2 idleSeconds = new Vector2(1.4f, 3.8f);
    [Min(0f)] public float jumpCooldown = 9f;
    [Header("Random action weights")]
    [Min(0f)] public float walkWeight = 46f;
    [Min(0f)] public float slowRunWeight = 23f;
    [Min(0f)] public float idleWeight = 21f;
    [Min(0f)] public float jumpWeight = 10f;

    [Header("Safe movement (body dimensions before scaling)")]
    [Range(0f,60f)] public float maximumSlope = 30f;
    [Min(.05f)] public float maximumStep = .32f;
    [Min(.1f)] public float bodyRadius = .30f;
    [Min(.5f)] public float bodyHeight = 1.35f;
    [Min(0f)] public float jumpHeadClearance = .55f;
    [Min(0f)] public float animationBlend = .20f;
    [Min(1f)] public float tapSlopPixels = 24f;

    [Header("Voice (drag AudioClips here)")]
    public AudioClip persianVoice;
    public AudioClip englishVoice;
    public AudioClip arabicVoice;
    [Range(0f,1f)] public float voiceVolume = 1f;

    private enum Mode { Sleeping, Turning, Walking, SlowRunning, Resting, Jumping, Greeting }
    private enum Pose { None, Idle, Idle2, Walk, SlowRun, Jump }
    private Mode mode = Mode.Sleeping, previousAction = Mode.Sleeping, travelMode;
    private Pose currentPose = Pose.None;
    private Vector3 home, destination;
    private float actionLeft, jumpTime, jumpClipSeconds = 2.1667f, jumpWait, travelSpeed;
    private bool valid, focused = true, appPaused, pausedVoice, pendingGreeting;
    private CapsuleCollider hitbox;
    private const int NoPointer = int.MinValue, MousePointer = -1;
    private int pointer = NoPointer;
    private Vector2 tapOrigin;
    private bool moved;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private readonly RaycastHit[] groundHits = new RaycastHit[24];
    private readonly RaycastHit[] interactionHits = new RaycastHit[32];
    private readonly Collider[] overlaps = new Collider[24];

    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int Idle2State = Animator.StringToHash("Base Layer.Idle 2");
    private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk 1");
    private static readonly int RunState = Animator.StringToHash("Base Layer.Slow Run");
    private static readonly int JumpState = Animator.StringToHash("Base Layer.Jump");
    private static readonly int Idle2Bool = Animator.StringToHash("Idle 2");
    private static readonly int WalkBool = Animator.StringToHash("Walk 1");
    private static readonly int RunBool = Animator.StringToHash("Slow Run");
    private static readonly int Walk2Bool = Animator.StringToHash("Walk 2");
    private static readonly int FullRunBool = Animator.StringToHash("Run 1");
    private static readonly int SadWalkBool = Animator.StringToHash("Sad Walk");
    private static readonly int JumpTrigger = Animator.StringToHash("Jump");
    private float ScaleXZ => Mathf.Max(.1f, Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)));
    private float ScaleY => Mathf.Max(.1f, Mathf.Abs(transform.lossyScale.y));
    private float WorldRadius => bodyRadius * ScaleXZ;

    private bool GameplayAllowed => focused && !appPaused && !AudioListener.pause && Time.timeScale > 0f &&
        (!menu || menu.IsGameplayActive) &&
        !JourneyRadialMenu.IsOpen && !LightBrushPuzzle.IsMovementBlocked &&
        !JourneyChestQuiz.IsBusy && !JourneyQuranReader.WorldSuspended && !JourneyPlayerCombat.IsRespawning;

    private void Awake()
    {
        home = transform.position;
        if (!player)
            foreach (var character in FindObjectsByType<GameCreator.Runtime.Characters.Character>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (character.IsPlayer && character.gameObject.scene == gameObject.scene) { player = character.transform; break; }
        if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include);
        if (!boyAnimator) boyAnimator = GetComponent<Animator>();
        if (!boyAnimator || !boyAnimator.runtimeAnimatorController ||
            !boyAnimator.HasState(0,IdleState) || !boyAnimator.HasState(0,Idle2State) ||
            !boyAnimator.HasState(0,WalkState) || !boyAnimator.HasState(0,RunState) ||
            !boyAnimator.HasState(0,JumpState))
        { Debug.LogError("Boy: existing controller needs Idle, Idle 2, Walk 1, Slow Run, Jump.", this); enabled = false; return; }
        foreach (var clip in boyAnimator.runtimeAnimatorController.animationClips)
            if (clip && clip.name == "Jump") { jumpClipSeconds = clip.length; break; }
        boyAnimator.applyRootMotion = false;
        boyAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        boyAnimator.speed = 1f;

        hitbox = GetComponent<CapsuleCollider>();
        if (!hitbox)
        {
            hitbox = gameObject.AddComponent<CapsuleCollider>();
            hitbox.direction = 1; hitbox.radius = .40f; hitbox.height = 1.5f;
            hitbox.center = new Vector3(0f,.75f,0f); hitbox.isTrigger = true;
        }
        if (!voiceSource) voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false; voiceSource.loop = false; voiceSource.spatialBlend = 0f;
        voiceSource.Stop();
        valid = true;
        boyAnimator.enabled = true;
        SetPose(Pose.Idle,true);
        boyAnimator.Update(0f);
        boyAnimator.enabled = false;
    }

    private void Update()
    {
        if (!valid) return;
        float distanceSqr = JourneyRideSession.TryGetObserverPosition(out Vector3 observer)
            ? (observer - transform.position).sqrMagnitude
            : player ? (player.position - transform.position).sqrMagnitude : float.PositiveInfinity;
        float range = JourneyGraphicsSettings.Limit(animationDistance, 30f);
        if (distanceSqr > range * range) { Sleep(); return; }
        if (!GameplayAllowed)
        {
            CancelTap();
            if (boyAnimator.enabled) boyAnimator.speed = 0f;
            if (!pausedVoice && voiceSource.isPlaying) { voiceSource.Pause(); pausedVoice = true; }
            return;
        }
        float dt = Mathf.Min(.1f, Time.deltaTime);
        jumpWait = Mathf.Max(0f,jumpWait-dt);
        if (mode == Mode.Sleeping)
        {
            boyAnimator.enabled = true; boyAnimator.speed = 1f;
            if (TryGround(transform.position,.8f,1.5f,out var floor) && Mathf.Abs(floor.y-transform.position.y) <= .65f)
                transform.position = floor;
            EnterRest(true);
        }
        boyAnimator.speed = 1f;
        float exitDistance = Mathf.Max(tapDistance, resumeDistance);
        if (mode == Mode.Greeting && (JourneyRideSession.IsOccupied || distanceSqr > exitDistance * exitDistance))
        {
            StopVoice(); EnterRest(false,.35f);
        }
        else if (pausedVoice) { voiceSource.UnPause(); pausedVoice = false; }
        if (!JourneyRideSession.IsOccupied && distanceSqr <= tapDistance * tapDistance) ReadTap();
        else { CancelTap(); pendingGreeting = false; }

        if (mode == Mode.Greeting)
        {
            if (!voiceSource.isPlaying) EnterRest(false, .35f);
            else Face(player.position - transform.position,dt);
            return;
        }
        if (mode == Mode.Jumping)
        {
            // Jump.anim has its vertical movement baked into the humanoid pose.
            // Keep the world root grounded; adding another arc creates a double jump.
            jumpTime += Time.deltaTime;
            if (jumpTime >= jumpClipSeconds)
            {
                if (pendingGreeting && distanceSqr <= tapDistance*tapDistance) { pendingGreeting = false; Speak(); }
                else EnterRest(false,Random.Range(.65f,1.3f));
            }
            return;
        }

        if (mode == Mode.Turning)
        {
            Vector3 heading = Flat(destination-transform.position);
            Face(heading,dt);
            if (heading.sqrMagnitude < .1f || HeadingAngle(heading) <= 12f)
            {
                mode = travelMode; previousAction = travelMode; travelSpeed = 0f;
                actionLeft = RandomTime(mode == Mode.Walking ? walkSeconds : slowRunSeconds);
                SetPose(mode == Mode.Walking ? Pose.Walk : Pose.SlowRun);
            }
            return;
        }
        if (mode == Mode.Resting)
        {
            actionLeft -= dt;
            if (actionLeft <= 0f) ChooseAction();
            return;
        }
        if (mode == Mode.Walking || mode == Mode.SlowRunning)
        {
            actionLeft -= dt;
            if (actionLeft <= 0f || !Advance(dt)) ChooseAction();
        }
    }

    private static float RandomTime(Vector2 range) =>
        Random.Range(Mathf.Max(.1f,Mathf.Min(range.x,range.y)),Mathf.Max(.1f,Mathf.Max(range.x,range.y)));

    private void ChooseAction()
    {
        // Weighted variation without immediate identical action repeats.
        // Jump is occasional and gets a landing pause, rather than looping.
        float walk = previousAction == Mode.Walking ? walkWeight*.25f : walkWeight;
        float run = previousAction == Mode.SlowRunning ? slowRunWeight*.15f : slowRunWeight;
        float rest = previousAction == Mode.Resting ? idleWeight*.2f : idleWeight;
        float jump = jumpWait <= 0f && previousAction != Mode.Jumping ? jumpWeight : 0f;
        float total = walk+run+rest+jump;
        if (total <= .001f) { EnterRest(false); return; }
        float choice = Random.Range(0f,total);
        if (choice < walk) { if (BeginTravel(Mode.Walking)) return; }
        else if ((choice -= walk) < run) { if (BeginTravel(Mode.SlowRunning)) return; }
        else if ((choice -= run) < rest) { EnterRest(false); return; }
        else if (TryJump()) return;
        EnterRest(false);
    }

    private void EnterRest(bool immediate, float seconds = -1f)
    {
        mode = Mode.Resting; previousAction = Mode.Resting; travelSpeed = 0f;
        actionLeft = seconds > 0f ? seconds : RandomTime(idleSeconds);
        SetPose(Random.value < .5f ? Pose.Idle : Pose.Idle2, immediate);
    }

    private bool BeginTravel(Mode kind)
    {
        for (int i=0; i<18; i++)
        {
            Vector2 offset = Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = new Vector3(home.x+offset.x,transform.position.y,home.z+offset.y);
            Vector3 delta = Flat(candidate-transform.position);
            float distance = delta.magnitude;
            float minDistance = kind == Mode.SlowRunning ? 5f : 2.5f;
            if (distance < minDistance) continue;
            Vector3 heading = delta/distance;
            Vector3 probe = transform.position+heading*Mathf.Min(1f,distance);
            if (!TryGround(probe,.8f,1.1f,out var floor) || Mathf.Abs(floor.y-transform.position.y)>maximumStep || !ClearBody(floor)) continue;
            destination = candidate;
            travelMode = kind;
            if (HeadingAngle(heading) > 18f) { mode = Mode.Turning; SetPose(Pose.Idle); }
            else
            {
                mode = kind; previousAction = kind; travelSpeed = 0f;
                actionLeft = RandomTime(kind == Mode.Walking ? walkSeconds : slowRunSeconds);
                SetPose(kind == Mode.Walking ? Pose.Walk : Pose.SlowRun);
            }
            return true;
        }
        return false;
    }

    private bool TryJump()
    {
        if (!TryGround(transform.position,.5f,.8f,out var floor) || Mathf.Abs(floor.y-transform.position.y)>.22f ||
            !ClearBody(floor,jumpHeadClearance*ScaleY)) return false;
        // The supplied Jump is one complete 2.17 second crouch/takeoff/landing clip.
        // Directly enter Jump; this asset's trigger is wired to a different state.
        mode = Mode.Jumping; previousAction = Mode.Jumping;
        jumpTime = 0f; jumpWait = Mathf.Max(jumpClipSeconds,jumpCooldown);
        travelSpeed = 0f; pendingGreeting = false;
        SetPose(Pose.Jump);
        return true;
    }

    private bool Advance(float dt)
    {
        Vector3 delta = Flat(destination-transform.position);
        float remaining = delta.magnitude;
        if (remaining < .18f) return false;
        Vector3 heading = delta/remaining;
        Face(heading,dt);
        if (HeadingAngle(heading) > 32f) return true;
        float targetSpeed = (mode == Mode.SlowRunning ? slowRunSpeed : walkSpeed) * Mathf.Max(.1f,movementMultiplier);
        // Match enlarged model stride, without accelerating the animation.
        float ramp = targetSpeed/Mathf.Max(.01f,accelerationSeconds);
        travelSpeed = Mathf.MoveTowards(travelSpeed, targetSpeed, ramp*dt);
        float step = Mathf.Min(remaining,Mathf.Min(travelSpeed*dt,.36f));
        if (step <= 0f) return true;
        Vector3 next = transform.position+heading*step;
        if (Flat(next-home).sqrMagnitude > wanderRadius*wanderRadius) return false;
        if (!TryGround(next,.7f,1.2f,out next) || Mathf.Abs(next.y-transform.position.y)>maximumStep || !ClearBody(next)) return false;
        if (!TryGround(next+heading*WorldRadius,.8f,1.25f,out var ahead) ||
            Mathf.Abs(ahead.y-next.y)>maximumStep) return false;
        transform.position = next;
        return true;
    }

    private bool TryGround(Vector3 point,float rise,float drop,out Vector3 result)
    {
        result = point;
        int count = Physics.RaycastNonAlloc(point+Vector3.up*rise,Vector3.down,groundHits,rise+drop,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if (count == groundHits.Length) return false;
        float closest = float.PositiveInfinity; RaycastHit ground = default;
        for (int i=0;i<count;i++)
        {
            var hit=groundHits[i];
            if (!hit.collider || hit.transform.IsChildOf(transform) || (player && hit.transform.IsChildOf(player)) || hit.distance>=closest) continue;
            closest=hit.distance; ground=hit;
        }
        if (!ground.collider || ground.rigidbody || Vector3.Angle(ground.normal,Vector3.up)>maximumSlope) return false;
        result.y=ground.point.y;
        if (JourneyPitHazard.FindBlocking(result,gameObject.scene)) return false;
        var water = JourneyWaterVolume.FindAt(result,gameObject.scene);
        return !water || !water.ContainsWaterAt(result+Vector3.up*.05f);
    }

    private bool ClearBody(Vector3 feet,float extraHeight=0f)
    {
        float radius=Mathf.Max(.1f,WorldRadius);
        float height=bodyHeight*ScaleY+extraHeight;
        Vector3 bottom=feet+Vector3.up*(radius+.10f);
        Vector3 top=feet+Vector3.up*Mathf.Max(radius+.10f,height-radius);
        int count=Physics.OverlapCapsuleNonAlloc(bottom,top,radius,overlaps,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if (count==overlaps.Length) return false;
        for (int i=0;i<count;i++)
            if (overlaps[i] && !overlaps[i].transform.IsChildOf(transform)) return false;
        return true;
    }
    private static Vector3 Flat(Vector3 v) { v.y=0f; return v; }
    private float HeadingAngle(Vector3 direction) => Vector3.Angle(Flat(transform.forward),Flat(direction));
    private void Face(Vector3 direction,float dt)
    {
        direction=Flat(direction);
        if (direction.sqrMagnitude<.001f) return;
        transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(direction),turnSpeed*dt);
    }

    private void SetPose(Pose pose,bool immediate=false)
    {
        if (!immediate && currentPose==pose) return;
        currentPose=pose;
        // All these parameters exist in the shared original controller. Reset
        // unused transitions so the idle/walk/run states do not exit unexpectedly.
        boyAnimator.SetBool(WalkBool,pose==Pose.Walk);
        boyAnimator.SetBool(RunBool,pose==Pose.SlowRun);
        boyAnimator.SetBool(Idle2Bool,pose==Pose.Idle2);
        boyAnimator.SetBool(Walk2Bool,false);
        boyAnimator.SetBool(FullRunBool,false);
        boyAnimator.SetBool(SadWalkBool,false);
        boyAnimator.ResetTrigger(JumpTrigger);
        int state=pose==Pose.Walk?WalkState:pose==Pose.SlowRun?RunState:pose==Pose.Idle2?Idle2State:pose==Pose.Jump?JumpState:IdleState;
        if (immediate) boyAnimator.Play(state,0,0f);
        else boyAnimator.CrossFadeInFixedTime(state,pose==Pose.Jump?Mathf.Min(.12f,animationBlend):animationBlend,0,0f);
    }

    private void Sleep()
    {
        if (mode==Mode.Sleeping) return;
        CancelTap(); StopVoice(); pendingGreeting=false;
        // Freeze a grounded idle pose even if distance changed mid-jump.
        boyAnimator.speed=1f; SetPose(Pose.Idle,true); boyAnimator.Update(0f);
        boyAnimator.enabled=false; mode=Mode.Sleeping; travelSpeed=0f;
    }

    private void Speak()
    {
        if (mode==Mode.Jumping && jumpTime<jumpClipSeconds) { pendingGreeting=true; CancelTap(); return; }
        mode=Mode.Greeting; travelSpeed=0f; SetPose(Pose.Idle); CancelTap();
        AudioClip clip=JourneyLocalization.Language==1?englishVoice:JourneyLocalization.Language==2?arabicVoice:persianVoice;
        if (!clip) { EnterRest(false, .35f); return; }
        voiceSource.clip=clip; voiceSource.volume=voiceVolume; voiceSource.Play();
    }
    private void StopVoice()
    { if (voiceSource) voiceSource.Stop(); pausedVoice=false; }
    private void ReadTap()
    {
        if (voiceSource.isPlaying) { CancelTap(); return; }
        bool touchUsed = false, observedPointer = false;
        if (Touchscreen.current != null)
            foreach (var touch in Touchscreen.current.touches)
            {
                bool held = touch.press.isPressed, released = touch.press.wasReleasedThisFrame;
                if (!held && !released) continue;
                touchUsed = true;
                int id = touch.touchId.ReadValue();
                Vector2 position = touch.position.ReadValue();
                if (touch.press.wasPressedThisFrame) BeginTap(id, position);
                if (pointer != id) continue;
                observedPointer = true;
                ContinueTap(position);
                if (released) EndTap(id, position);
            }
        if (pointer != NoPointer && pointer != MousePointer && !observedPointer) CancelTap();
        var mouse = Mouse.current;
        if (touchUsed || mouse == null)
        {
            if (pointer == MousePointer) CancelTap();
            return;
        }
        Vector2 point = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame) BeginTap(MousePointer, point);
        if (pointer != MousePointer) return;
        ContinueTap(point);
        if (mouse.leftButton.wasReleasedThisFrame) EndTap(MousePointer, point);
        else if (!mouse.leftButton.isPressed) CancelTap();
    }

    // PC interaction uses the same visibility, distance and voice gates as a tap.
    internal bool TryDesktopInteract(Vector2 position)
    {
        if (!valid || !GameplayAllowed || JourneyRideSession.IsOccupied || !voiceSource || voiceSource.isPlaying ||
            !player || Vector3.Distance(player.position, transform.position) > tapDistance ||
            IsOverUI(position) || !HitBoy(position)) return false;
        Speak();
        return true;
    }

    private void BeginTap(int id, Vector2 position)
    {
        if (pointer != NoPointer || IsOverUI(position) || !HitBoy(position)) return;
        pointer = id; tapOrigin = position; moved = false;
    }
    private void ContinueTap(Vector2 position)
    { if ((position - tapOrigin).sqrMagnitude > tapSlopPixels * tapSlopPixels) moved = true; }
    private void EndTap(int id, Vector2 position)
    {
        if (pointer != id) return;
        bool accepted = !moved && !IsOverUI(position) && HitBoy(position);
        CancelTap();
        if (accepted && GameplayAllowed && !JourneyRideSession.IsOccupied && !voiceSource.isPlaying && player &&
            Vector3.Distance(player.position, transform.position) <= tapDistance) Speak();
    }
    private void CancelTap() { pointer = NoPointer; moved = false; }

    private bool HitBoy(Vector2 position)
    {
        var cam = interactionCamera ? interactionCamera : Camera.main;
        if (!cam) return false;
        int count = Physics.RaycastNonAlloc(cam.ScreenPointToRay(position),interactionHits,100f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
        if (count==interactionHits.Length) return false;
        float nearest=float.PositiveInfinity; Collider nearestCollider=null;
        for (int i=0;i<count;i++)
        {
            var hit=interactionHits[i]; var c=hit.collider;
            if (!c || (c.isTrigger && c!=hitbox) || (player && hit.transform.IsChildOf(player)) || hit.distance>=nearest) continue;
            nearest=hit.distance; nearestCollider=c;
        }
        return nearestCollider && nearestCollider.transform.IsChildOf(transform);
    }
    private bool IsOverUI(Vector2 position)
    {
        if (!EventSystem.current) return false;
        uiHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, uiHits);
        foreach (var hit in uiHits)
            if (hit.module is GraphicRaycaster && (hit.gameObject.GetComponentInParent<Selectable>() ||
                hit.gameObject.GetComponentInParent<GameCreator.Runtime.Common.TTouchStick>())) return true;
        return false;
    }

    private void OnApplicationFocus(bool hasFocus) { focused=hasFocus; CancelTap(); }
    private void OnApplicationPause(bool pause) { appPaused=pause; CancelTap(); }
    private void OnDisable()
    {
        CancelTap(); StopVoice(); pendingGreeting=false; mode=Mode.Sleeping;
        if (valid && boyAnimator) boyAnimator.enabled=false;
    }
    private void OnDrawGizmosSelected()
    {
        Gizmos.color=Color.yellow;
        Vector3 center=Application.isPlaying?home:transform.position;
        Vector3 last=center+Vector3.right*wanderRadius;
        for (int i=1;i<=48;i++)
        {
            float a=i*2f*Mathf.PI/48f;
            Vector3 next=center+new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a))*wanderRadius;
            Gizmos.DrawLine(last,next); last=next;
        }
    }
}
