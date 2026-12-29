using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Scene-only NPC behaviour. Uses the Old Man's existing Character Animator Controller.
[DisallowMultipleComponent, RequireComponent(typeof(Animator))]
public sealed class JourneyOldManGuide : MonoBehaviour
{
    [Header("Scene references")]
    public Transform player;
    public JourneyMenuController menu;
    public Camera interactionCamera;
    public Animator oldManAnimator;
    public AudioSource voiceSource;

    [Header("Distances (metres)")]
    [Min(1f)] public float animationDistance = 50f;
    [Min(0.5f)] public float wanderRadius = 20f;
    [Min(0.5f)] public float tapDistance = 8f;
    [Min(0.5f)] public float resumeDistance = 10f;

    [Header("Wandering")]
    [Min(0.1f)] public float walkSpeed = 0.95f;
    [Tooltip("Movement over the ground only. Walk 1, Idle 2 and conversation animation playback stay at normal speed.")]
    [UnityEngine.Serialization.FormerlySerializedAs("walkAnimationSpeed")]
    [Min(0.1f)] public float walkMovementMultiplier = 1.75f;
    [Min(1f)] public float turnSpeed = 180f;
    public Vector2 walkSeconds = new Vector2(5f, 10f);
    public Vector2 idleSeconds = new Vector2(2f, 5f);
    [Range(0f, 60f)] public float maximumSlope = 32f;
    [Min(0.05f)] public float maximumStep = 0.35f;
    [Min(0.1f)] public float bodyRadius = 0.32f;
    [Min(0.5f)] public float bodyHeight = 1.8f;
    [Min(0f)] public float animationBlend = 0.2f;
    [Min(1f)] public float tapSlopPixels = 24f;

    [Header("Voice (drag AudioClips here)")]
    public AudioClip persianVoice;
    public AudioClip englishVoice;
    public AudioClip arabicVoice;
    [Range(0f, 1f)] public float voiceVolume = 1f;

    private enum Mode { Sleeping, Walking, Resting, Greeting }
    private enum Pose { Walk, Rest, Idle }
    private Mode mode = Mode.Sleeping;
    private Pose currentPose;
    private Vector3 home, destination;
    private float modeUntil;
    private CapsuleCollider hitbox;
    private bool valid, focused = true, appPaused, pausedVoice;
    private const int NoPointer = int.MinValue, MousePointer = -1;
    private int pointer = NoPointer;
    private Vector2 tapOrigin;
    private bool moved;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private readonly RaycastHit[] groundHits = new RaycastHit[24];
    private readonly Collider[] overlaps = new Collider[24];

    private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk 1");
    private static readonly int RestState = Animator.StringToHash("Base Layer.Idle 2");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkBool = Animator.StringToHash("Walk 1");
    private static readonly int RestBool = Animator.StringToHash("Idle 2");

    private float MovementRate => Mathf.Max(0.1f, walkMovementMultiplier);

    private bool GameplayAllowed => focused && !appPaused && !AudioListener.pause && Time.timeScale > 0f &&
        (!menu || menu.IsGameplayActive) &&
        !JourneyRadialMenu.IsOpen && !LightBrushPuzzle.IsMovementBlocked &&
        !JourneyChestQuiz.IsBusy && !JourneyQuranReader.WorldSuspended;

    private void Awake()
    {
        home = transform.position; // Never recenter after walking or speaking.
        if (!player)
            foreach (var character in FindObjectsByType<GameCreator.Runtime.Characters.Character>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (character.IsPlayer && character.gameObject.scene == gameObject.scene)
                { player = character.transform; break; }
        if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include);
        if (!oldManAnimator) oldManAnimator = GetComponent<Animator>();
        if (!oldManAnimator || !oldManAnimator.runtimeAnimatorController ||
            !oldManAnimator.HasState(0, WalkState) || !oldManAnimator.HasState(0, RestState) ||
            !oldManAnimator.HasState(0, IdleState))
        {
            Debug.LogError("Old Man: expected Walk 1, Idle 2 and Idle in the existing Base Layer.", this);
            enabled = false;
            return;
        }

        oldManAnimator.applyRootMotion = false; // World movement is bounded by this script.
        oldManAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        oldManAnimator.speed = 1f;

        // This prefab has no collider. The trigger makes the NPC clickable without
        // unexpectedly blocking the player or changing other world interactions.
        hitbox = GetComponent<CapsuleCollider>();
        if (!hitbox)
        {
            hitbox = gameObject.AddComponent<CapsuleCollider>();
            hitbox.direction = 1;
            hitbox.radius = 0.45f;
            hitbox.height = 1.9f;
            hitbox.center = new Vector3(0f, 0.95f, 0f);
            hitbox.isTrigger = true;
        }
        if (!voiceSource) voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.loop = false;
        voiceSource.spatialBlend = 0f; // Same approach as the game's other talking guides.
        voiceSource.Stop();
        valid = true;
        // Freeze an actual idle pose at startup rather than the imported bind/T pose.
        oldManAnimator.enabled = true;
        SetPose(Pose.Idle, true);
        oldManAnimator.Update(0f);
        oldManAnimator.enabled = false;
    }

    private void Update()
    {
        if (!valid) return;
        float distance = JourneyRideSession.TryGetObserverPosition(out Vector3 observer)
            ? Vector3.Distance(observer, transform.position)
            : player ? Vector3.Distance(player.position, transform.position) : float.PositiveInfinity;
        if (distance > JourneyGraphicsSettings.Limit(animationDistance, 30f))
        {
            Sleep();
            return;
        }

        if (!GameplayAllowed)
        {
            CancelTap();
            if (oldManAnimator.enabled) oldManAnimator.speed = 0f;
            if (!pausedVoice && voiceSource.isPlaying) { voiceSource.Pause(); pausedVoice = true; }
            return;
        }

        if (mode == Mode.Sleeping)
        {
            oldManAnimator.enabled = true;
            oldManAnimator.speed = 1f;
            // Restore the authored feet to safe ground, without teleporting far.
            if (TryGround(transform.position, 0.8f, 1.5f, out var floor) &&
                Mathf.Abs(floor.y - transform.position.y) <= 0.65f)
                transform.position = floor;
            EnterRest(true);
        }

        oldManAnimator.speed = 1f;
        if (mode == Mode.Greeting && (JourneyRideSession.IsOccupied || distance > Mathf.Max(tapDistance, resumeDistance)))
        {
            StopVoice();
            BeginWalk();
        }
        else if (pausedVoice)
        {
            voiceSource.UnPause();
            pausedVoice = false;
        }

        if (!JourneyRideSession.IsOccupied && distance <= tapDistance) ReadTap();
        else CancelTap();

        if (mode == Mode.Greeting)
        {
            Face(player.position - transform.position);
            // This controller has no talking state. Use its actual Idle state
            // during the conversation, including after the voice finishes.
            return;
        }

        if (mode == Mode.Resting)
        {
            if (Time.time >= modeUntil) BeginWalk();
            return;
        }

        if (mode == Mode.Walking)
        {
            if (Time.time >= modeUntil || !Advance()) EnterRest(false);
        }
    }

    private void Sleep()
    {
        if (mode == Mode.Sleeping) return;
        CancelTap();
        StopVoice();
        mode = Mode.Sleeping;
        oldManAnimator.enabled = false;
    }

    private void EnterRest(bool immediate)
    {
        mode = Mode.Resting;
        modeUntil = Time.time + RandomTime(idleSeconds);
        SetPose(Pose.Rest, immediate);
    }

    private static float RandomTime(Vector2 range) =>
        Random.Range(Mathf.Max(0.1f, Mathf.Min(range.x, range.y)),
            Mathf.Max(0.1f, Mathf.Max(range.x, range.y)));

    private void BeginWalk()
    {
        // Short, randomly chosen routes entirely within the original 20 m circle.
        // If terrain or a wall blocks a route, rest and try another; never teleport.
        for (int i = 0; i < 16; i++)
        {
            Vector2 offset = Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = new Vector3(home.x + offset.x, transform.position.y, home.z + offset.y);
            float distance = Flat(candidate - transform.position).magnitude;
            if (distance < 2f) continue;
            Vector3 heading = Flat(candidate - transform.position).normalized;
            Vector3 probe = transform.position + heading * Mathf.Min(1f, distance);
            if (!TryGround(probe, 0.8f, 1.1f, out var floor) ||
                Mathf.Abs(floor.y - transform.position.y) > maximumStep || !ClearBody(floor)) continue;
            destination = candidate;
            mode = Mode.Walking;
            modeUntil = Time.time + RandomTime(walkSeconds);
            SetPose(Pose.Walk);
            return;
        }
        EnterRest(false);
    }

    private bool Advance()
    {
        Vector3 direction = Flat(destination - transform.position);
        float remaining = direction.magnitude;
        if (remaining < 0.12f) return false;

        Vector3 heading = direction / remaining;
        Face(heading);
        // Do not slide sideways while turning around.
        if (Vector3.Angle(Flat(transform.forward), heading) > 30f) return true;
        float step = Mathf.Min(remaining, Mathf.Min(walkSpeed * MovementRate * Time.deltaTime, 0.18f));
        if (step <= 0f) return true;
        Vector3 next = transform.position + heading * step;
        if (Flat(next - home).sqrMagnitude > wanderRadius * wanderRadius) return false;
        if (!TryGround(next, 0.6f, 1f, out next) ||
            Mathf.Abs(next.y - transform.position.y) > maximumStep || !ClearBody(next)) return false;

        // Look ahead to avoid stepping off ledges or into a steep drop.
        Vector3 front = next + heading * bodyRadius;
        if (!TryGround(front, 0.7f, 1.1f, out var ahead) ||
            Mathf.Abs(ahead.y - next.y) > maximumStep) return false;
        transform.position = next;
        return true;
    }

    private bool TryGround(Vector3 point, float rise, float drop, out Vector3 result)
    {
        result = point;
        int count = Physics.RaycastNonAlloc(point + Vector3.up * rise, Vector3.down,
            groundHits, rise + drop, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == groundHits.Length) return false; // Avoid choosing from truncated hits.
        float closest = float.PositiveInfinity;
        RaycastHit ground = default;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (!hit.collider || hit.transform.IsChildOf(transform) ||
                (player && hit.transform.IsChildOf(player)) || hit.distance >= closest) continue;
            closest = hit.distance;
            ground = hit;
        }
        if (!ground.collider || ground.rigidbody ||
            Vector3.Angle(ground.normal, Vector3.up) > maximumSlope) return false;
        result.y = ground.point.y;
        var water = JourneyWaterVolume.FindAt(result, gameObject.scene);
        return !water || !water.ContainsWaterAt(result + Vector3.up * 0.05f);
    }

    private bool ClearBody(Vector3 feet)
    {
        float radius = Mathf.Max(0.1f, bodyRadius);
        Vector3 bottom = feet + Vector3.up * (radius + 0.12f);
        Vector3 top = feet + Vector3.up * Mathf.Max(radius + 0.12f, bodyHeight - radius);
        int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlaps,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == overlaps.Length) return false;
        for (int i = 0; i < count; i++)
            if (overlaps[i] && !overlaps[i].transform.IsChildOf(transform)) return false;
        return true;
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private void Face(Vector3 direction)
    {
        direction = Flat(direction);
        if (direction.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(direction), turnSpeed * Time.deltaTime);
    }

    private void SetPose(Pose pose, bool immediate = false)
    {
        if (!immediate && pose == currentPose) return;
        currentPose = pose;
        oldManAnimator.speed = 1f;
        // Match the controller's authored bool transitions as well as setting
        // the exact state, otherwise Walk/Idle 2 immediately exit back to Idle.
        oldManAnimator.SetBool(WalkBool, pose == Pose.Walk);
        oldManAnimator.SetBool(RestBool, pose == Pose.Rest);
        int state = pose == Pose.Walk ? WalkState : pose == Pose.Rest ? RestState : IdleState;
        if (immediate) oldManAnimator.Play(state, 0, 0f);
        else oldManAnimator.CrossFadeInFixedTime(state, animationBlend, 0, 0f);
    }

    private void Speak()
    {
        mode = Mode.Greeting;
        SetPose(Pose.Idle);
        CancelTap();
        AudioClip clip = JourneyLocalization.Language == 1 ? englishVoice :
            JourneyLocalization.Language == 2 ? arabicVoice : persianVoice;
        if (!clip) return; // No wrong-language fallback when a field is empty.
        voiceSource.clip = clip;
        voiceSource.volume = voiceVolume;
        voiceSource.Play();
    }

    private void StopVoice()
    {
        if (voiceSource) voiceSource.Stop();
        pausedVoice = false;
    }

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
            IsOverUI(position) || !HitOldMan(position)) return false;
        Speak();
        return true;
    }

    private void BeginTap(int id, Vector2 position)
    {
        if (pointer != NoPointer || IsOverUI(position) || !HitOldMan(position)) return;
        pointer = id; tapOrigin = position; moved = false;
    }
    private void ContinueTap(Vector2 position)
    { if ((position - tapOrigin).sqrMagnitude > tapSlopPixels * tapSlopPixels) moved = true; }
    private void EndTap(int id, Vector2 position)
    {
        if (pointer != id) return;
        bool accepted = !moved && !IsOverUI(position) && HitOldMan(position);
        CancelTap();
        if (accepted && GameplayAllowed && !JourneyRideSession.IsOccupied && !voiceSource.isPlaying && player &&
            Vector3.Distance(player.position, transform.position) <= tapDistance) Speak();
    }
    private void CancelTap() { pointer = NoPointer; moved = false; }

    private bool HitOldMan(Vector2 position)
    {
        var cam = interactionCamera ? interactionCamera : Camera.main;
        if (!cam) return false;
        float nearest = float.PositiveInfinity;
        Collider nearestCollider = null;
        // Own trigger is selectable, other triggers do not occlude. Solid scenery
        // does, and the controllable player's body is ignored.
        foreach (var hit in Physics.RaycastAll(cam.ScreenPointToRay(position), 100f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            var c = hit.collider;
            if (!c || (c.isTrigger && c != hitbox) ||
                (player && hit.transform.IsChildOf(player)) || hit.distance >= nearest) continue;
            nearest = hit.distance; nearestCollider = c;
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

    private void OnApplicationFocus(bool hasFocus) { focused = hasFocus; CancelTap(); }
    private void OnApplicationPause(bool pause) { appPaused = pause; CancelTap(); }
    private void OnDisable()
    {
        CancelTap(); StopVoice(); mode = Mode.Sleeping;
        if (valid && oldManAnimator) oldManAnimator.enabled = false;
    }
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Vector3 center = Application.isPlaying ? home : transform.position;
        Vector3 last = center + Vector3.right * wanderRadius;
        for (int i = 1; i <= 48; i++)
        {
            float angle = i * 2f * Mathf.PI / 48f;
            Vector3 next = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * wanderRadius;
            Gizmos.DrawLine(last, next); last = next;
        }
    }
}
