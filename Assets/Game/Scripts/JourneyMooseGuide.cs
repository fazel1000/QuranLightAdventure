using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(Animator))]
public sealed class JourneyMooseGuide : MonoBehaviour
{
    private const string AwakeKey = "Journey.Moose.Awake.v1";
    private const string Sleep = "Base Layer.Moose Sleep";
    private const string Idle = "Base Layer.Moose Idle";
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

    private Animator model;
    private AudioSource voice;
    private bool awakeMoose, waking, celebrating, talking, paused;
    private bool pendingBody, pendingBonus;

    private void Awake()
    {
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
        model.Play(awakeMoose ? Idle : Sleep, 0, 0f);
        model.Update(0f);
        if (tower) tower.HitAccepted += OnHit;
    }

    private void OnDisable()
    {
        if (tower) tower.HitAccepted -= OnHit;
        voice.Stop();
        waking = celebrating = talking = paused = pendingBody = pendingBonus = false;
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
        celebrating = true;
        model.CrossFadeInFixedTime(Success, 0.15f, 0, 0f);
    }

    private void LateUpdate()
    {
        if (!player) return;
        bool suspend = (menu && !menu.IsGameplayActive) || AudioListener.pause || Time.timeScale <= 0f;
        if (paused != suspend)
        {
            paused = suspend;
            if (paused) voice.Pause();
            else voice.UnPause();
        }
        if (paused) return;

        Vector3 direction = player.position - transform.position;
        if (!awakeMoose && !waking && !celebrating && !voice.isPlaying &&
            direction.sqrMagnitude < wakeDistance * wakeDistance)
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

        if (model.speed <= 0f || model.IsInTransition(0)) return;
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
        if (celebrating || talking) return;
        talking = true;
        model.CrossFadeInFixedTime(Talk, 0.18f, 0, 0f);
    }
}
