using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent, RequireComponent(typeof(Animator))]
public sealed class JourneyMooseGuide : MonoBehaviour
{
    private const string AwakeKey = "Journey.Moose.Awake.v1";
    private const string Sleep = "Base Layer.Moose Sleep";
    private const string Idle = "Base Layer.Moose Idle";
    private const string Walk = "Base Layer.Moose Walk In Place";
    private const string Talk = "Base Layer.Moose Talk";
    private const string Success = "Base Layer.Moose Success";

    [SerializeField] private Transform player;
    [SerializeField] private JourneyMenuController menu;
    [SerializeField] private JourneyStoneTower tower;
    [SerializeField, Min(0.1f)] private float wakeDistance = 7f;
    [SerializeField, Min(0.1f)] private float wakeBlendSeconds = 1.8f;
    [SerializeField] private JourneyBearGuide.Voice greeting = new JourneyBearGuide.Voice();
    [SerializeField] private JourneyBearGuide.Voice bodyHit = new JourneyBearGuide.Voice();
    [SerializeField] private JourneyBearGuide.Voice bonusHit = new JourneyBearGuide.Voice();

    [Header("Approach after a throw")]
    [SerializeField, Min(1f)] private float stopDistance = 5f;
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.3f;
    [SerializeField, Min(0.1f)] private float walkSpeedMultiplier = 2f;
    [SerializeField, Min(0.1f)] private float clearance = 0.65f;
    private NavMeshPath route;
    private readonly Vector3[] corners = new Vector3[64];
    private int corner, cornerCount;
    private float nextRouteTime;
    private bool approaching, walking;

    private Animator model;
    private AudioSource voice;
    private bool awakeMoose, waking, celebrating, talking, paused;
    private bool pendingBody, pendingBonus;

    private void Awake()
    {
        route = new NavMeshPath();
        model = GetComponent<Animator>();
        model.applyRootMotion = false;
        // JourneyGraphicsSettings owns animator.speed beyond 50 metres.
        model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        awakeMoose = PlayerPrefs.GetInt(AwakeKey, 0) == 1;
    }

    private void OnEnable()
    {
        JourneyGraphicsSettings.RegisterAnimations(gameObject);
        model.Play(awakeMoose ? Idle : Sleep, 0, 0f);
        model.Update(0f);
        if (!tower) return;
        tower.HitAccepted += OnHit;
        tower.StoneLaunched += ApproachPlayer;
    }

    private void OnDisable()
    {
        if (tower)
        {
            tower.HitAccepted -= OnHit;
            tower.StoneLaunched -= ApproachPlayer;
        }
        approaching = walking = false;
        voice.Stop();
        waking = celebrating = talking = paused = pendingBody = pendingBonus = false;
    }

    private void ApproachPlayer()
    {
        approaching = true;
        nextRouteTime = 0f;
    }

    private Vector3 ApproachDirection(Vector3 direct)
    {
        // Use the baked route where available. Always check actual colliders,
        // since the pit wall may have been added after the last bake.
        if (Time.time >= nextRouteTime)
        {
            nextRouteTime = Time.time + 0.5f;
            cornerCount = 0;
            corner = 1;
            if (NavMesh.SamplePosition(transform.position, out var start, 1.5f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(player.position, out var goal, 1.5f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(start.position, goal.position, NavMesh.AllAreas, route) &&
                route.status == NavMeshPathStatus.PathComplete)
                cornerCount = route.GetCornersNonAlloc(corners);
        }
        while (corner < cornerCount)
        {
            Vector3 offset = corners[corner] - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > 0.09f) return offset.normalized;
            corner++;
        }
        return direct.normalized;
    }

    private static bool Ground(Vector3 point, out float height)
    {
        height = point.y;
        if (!Physics.Raycast(point + Vector3.up * 0.6f, Vector3.down, out var hit,
                1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.normal.y < 0.8f || hit.rigidbody != null) return false;
        height = hit.point.y;
        return true;
    }

    private bool TryStep(Vector3 heading, float step)
    {
        Vector3 here = transform.position;
        Vector3 next = here + heading * step;
        Vector3 front = next + heading * clearance;
        Vector3 side = Vector3.Cross(Vector3.up, heading) * clearance * 0.7f;
        if (!Ground(next, out float floor) || !Ground(front, out float ahead) ||
            !Ground(front + side, out float left) || !Ground(front - side, out float right) ||
            Mathf.Abs(ahead - floor) > 0.35f || Mathf.Abs(left - floor) > 0.4f ||
            Mathf.Abs(right - floor) > 0.4f) return false;

        next.y = floor;
        Vector3 bottom = next + Vector3.up * (clearance + 0.18f);
        if (Physics.CheckCapsule(bottom, bottom + Vector3.up * 1.6f, clearance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        transform.position = next;
        return true;
    }

    private void Advance(Vector3 direction)
    {
        float remaining = direction.magnitude - stopDistance;
        if (remaining <= 0.01f) approaching = false;
        float step = Mathf.Min(remaining, Mathf.Min(walkSpeed * walkSpeedMultiplier * Time.deltaTime, 0.2f));
        bool moving = approaching && step > 0f && TryStep(ApproachDirection(direction), step);
        if (!moving) approaching = false;
        if (moving) talking = false;
        if (walking == moving) return;
        walking = moving;
        talking = !walking && voice.isPlaying;
        string pose = walking ? Walk : talking ? Talk : Idle;
        model.CrossFadeInFixedTime(pose, 0.25f, 0, 0f);
    }

    private void OnHit(bool bonus)
    {
        // Coalesce rapid hits while a line is playing, prioritizing the bonus.
        if (bonus)
        {
            pendingBonus = true;
            if (!waking) Celebrate();
        }
        else pendingBody = true;
    }

    private void Celebrate()
    {
        walking = false;
        celebrating = true;
        model.CrossFadeInFixedTime(Success, 0.15f, 0, 0f);
    }

    private void LateUpdate()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if (!player) return;
        bool suspend = JourneyGraphicsSettings.Distant(transform.position, 30f) || (menu && !menu.IsGameplayActive) || AudioListener.pause || Time.timeScale <= 0f;
        if (paused != suspend)
        {
            paused = suspend;
            if (paused) voice.Pause();
            else voice.UnPause();
        }
        if (paused) return;

        Vector3 direction = player.position - transform.position;
        if (!awakeMoose && !waking && !celebrating && !voice.isPlaying &&
            (approaching || direction.sqrMagnitude < wakeDistance * wakeDistance))
        {
            waking = true;
            talking = false;
            model.CrossFadeInFixedTime(Idle, wakeBlendSeconds, 0, 0f);
        }

        direction.y = 0f;
        if ((awakeMoose || waking || celebrating || talking) && direction.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = waking
                ? Quaternion.RotateTowards(transform.rotation, facing, 180f * Time.deltaTime / wakeBlendSeconds)
                : facing;
        }

        if (model.speed <= 0f) return;
        if (awakeMoose && approaching && !celebrating) Advance(direction);
        if (model.IsInTransition(0)) return;
        AnimatorStateInfo state = model.GetCurrentAnimatorStateInfo(0);
        if (waking)
        {
            if (!state.IsName(Idle)) return;
            waking = false;
            awakeMoose = true;
            PlayerPrefs.SetInt(AwakeKey, 1);
            PlayerPrefs.Save();
            if (pendingBonus) Celebrate();
            Speak(greeting.Selected);
            return;
        }

        // A hit from outside the greeting radius can trigger a temporary reaction.
        string rest = awakeMoose ? Idle : Sleep;
        if (celebrating && state.IsName(Success) && state.normalizedTime >= 1f)
        {
            celebrating = false;
            model.CrossFadeInFixedTime(voice.isPlaying ? Talk : rest, 0.2f, 0, 0f);
            talking = voice.isPlaying;
        }
        if (voice.isPlaying) return;
        if (pendingBonus)
        {
            pendingBonus = false;
            Speak(bonusHit.Selected);
        }
        else if (pendingBody)
        {
            pendingBody = false;
            Speak(bodyHit.Selected);
        }
        if (talking && !voice.isPlaying && !celebrating)
        {
            talking = false;
            model.CrossFadeInFixedTime(rest, 0.2f, 0, 0f);
        }
    }

    private void Speak(AudioClip clip)
    {
        if (!clip) return;
        voice.clip = clip;
        voice.Play();
        if (celebrating || talking || walking) return;
        walking = false;
        talking = true;
        model.CrossFadeInFixedTime(Talk, 0.18f, 0, 0f);
    }
}
