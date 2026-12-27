using System;
using UnityEngine;

// Runs after the recording controls so narration pauses before the next audio frame.
[DefaultExecutionOrder(1000), DisallowMultipleComponent]
public sealed class JourneyRabbitGuide : MonoBehaviour
{
    [Serializable]
    public sealed class Voice
    {
        public AudioClip persian, english, arabic;
        public AudioClip Selected => JourneyLocalization.Language == 1 ? english :
            JourneyLocalization.Language == 2 ? arabic : persian;
    }
    public const string WelcomeKey = "JourneyOfLight.RabbitIntro.Welcome.v1";
    public const string RecordingKey = "JourneyOfLight.RabbitIntro.Recording.v1";
    public const string PraiseKey = "JourneyOfLight.RabbitIntro.Praise.v1";

    [Header("Scene references")]
    public Animator rabbitAnimator;
    public Transform player;
    public JourneyMenuController menu;
    public JourneyVoiceBoard firstBoard;
    public JourneyVerseVoicePanel voiceService;
    public AudioSource voiceSource;
    [Header("First-run introduction")]
    [Min(0f)] public float initialSleepSeconds = 3f;
    [Min(0.1f)] public float wakeBlendSeconds = 1.5f;
    [Min(0.1f)] public float sleepBlendSeconds = 1.5f;
    [Min(0.05f)] public float poseBlendSeconds = 0.35f;
    [Min(1)] public int successRepeats = 3;
    public Voice welcome = new Voice();
    public Voice firstRecordingPraise = new Voice();
    [Range(0f, 1f)] public float voiceVolume = 1f;
    [Header("Distance optimization")]
    [Min(0.1f)] public float visibleDistance = 20f;
    [Range(0.05f, 1f)] public float distanceCheckSeconds = 0.2f;

    private enum Phase { Sleeping, Waking, Welcoming, Success, PraiseTail, ReturningToSleep }
    private Phase phase;
    private bool welcomed, recordingCaptured, praised, hidden, soundPlaying, soundPaused;
    private bool focused = true, appPaused;
    private float sleepElapsed, nextDistanceCheck;
    private int repeatsThisTime;
    private Renderer[] visuals;
    private Animator[] animators;
    private Animation[] legacyAnimations;
    private Collider[] colliders;
    private bool[] visualEnabled, animatorEnabled, legacyEnabled, colliderEnabled;
    private bool WorldAllowed => focused && !appPaused && !AudioListener.pause && Time.timeScale > 0f &&
        (!menu || menu.IsGameplayActive) &&
        !JourneyRadialMenu.IsOpen && !LightBrushPuzzle.IsMovementBlocked &&
        (!voiceService || !voiceService.IsAudioBusy);
    private bool GameplayAllowed => WorldAllowed && !JourneyRideSession.IsOccupied;

    private void Awake()
    {
        if (!rabbitAnimator) rabbitAnimator = GetComponentInChildren<Animator>(true);
        if (!player)
            foreach (var character in FindObjectsByType<GameCreator.Runtime.Characters.Character>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (character.IsPlayer && character.gameObject.scene == gameObject.scene) { player = character.transform; break; }
        if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include);
        if (!voiceService) voiceService = FindFirstObjectByType<JourneyVerseVoicePanel>(FindObjectsInactive.Include);
        if (!voiceSource) voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false; voiceSource.loop = false; voiceSource.spatialBlend = 0f;
        voiceSource.Stop();
        visuals = GetComponentsInChildren<Renderer>(true);
        animators = GetComponentsInChildren<Animator>(true);
        legacyAnimations = GetComponentsInChildren<Animation>(true);
        colliders = GetComponentsInChildren<Collider>(true);
        visualEnabled = new bool[visuals.Length]; animatorEnabled = new bool[animators.Length];
        legacyEnabled = new bool[legacyAnimations.Length]; colliderEnabled = new bool[colliders.Length];
        foreach (var animator in animators) animator.keepAnimatorStateOnDisable = true;
        welcomed = PlayerPrefs.GetInt(WelcomeKey, 0) != 0;
        recordingCaptured = PlayerPrefs.GetInt(RecordingKey, 0) != 0;
        praised = PlayerPrefs.GetInt(PraiseKey, 0) != 0;
        if (!rabbitAnimator || !firstBoard || !voiceService || !player)
        { Debug.LogError("Rabbit Guide: run Quran Kids > Rabbit > Setup First Recording Guide.", this); enabled = false; return; }
        foreach (string state in new[] { "Sleep", "Idle", "Talk", "Success" })
            if (!rabbitAnimator.HasState(0, Animator.StringToHash("Base Layer." + state)))
            { Debug.LogError("Rabbit Guide controller is missing " + state + ". Run setup again.", this); enabled = false; return; }
        rabbitAnimator.applyRootMotion = false;
        rabbitAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    }
    private void OnEnable()
    {
        if (voiceService) voiceService.RecordingCaptured += OnRecordingCaptured;
        nextDistanceCheck = 0f;
        if (rabbitAnimator) { rabbitAnimator.speed = 1f; rabbitAnimator.Play("Base Layer.Sleep", 0, 0f); }
    }
    private void OnRecordingCaptured(JourneyVoiceBoard board, int surah, int verse)
    {
        // Identity and verse checks exclude every other board, including other Bismillahs.
        if (recordingCaptured || board != firstBoard || surah != 112 || verse != 1) return;
        recordingCaptured = true;
        SaveFlag(RecordingKey); // Keep the pending celebration if the player leaves or closes the app.
    }
    private static void SaveFlag(string key) { PlayerPrefs.SetInt(key, 1); PlayerPrefs.Save(); }
    private void LateUpdate()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if (!player || !GameplayAllowed) return;
        if (hidden || phase == Phase.Sleeping) return;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f) return;

        Quaternion facing = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = phase == Phase.Waking
            ? Quaternion.RotateTowards(transform.rotation, facing,
                180f * Time.deltaTime / Mathf.Max(0.1f, wakeBlendSeconds))
            : facing;
    }

    private void Update()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if (Time.unscaledTime >= nextDistanceCheck)
        {
            nextDistanceCheck = Time.unscaledTime + Mathf.Max(0.05f, distanceCheckSeconds);
            bool riding = JourneyRideSession.TryGetObserverPosition(out Vector3 observer);
            float limit = JourneyGraphicsSettings.Limit(visibleDistance, 30f);
            SetHidden((!riding && !player) || ((riding ? observer : player.position) - transform.position).sqrMagnitude > limit * limit);
        }
        if (hidden) return;
        if (!GameplayAllowed)
        {
            Suspend();
            if (JourneyRideSession.IsOccupied && WorldAllowed && rabbitAnimator) rabbitAnimator.speed = 1f;
            return;
        }
        rabbitAnimator.speed = 1f;
        if (soundPaused) { voiceSource.UnPause(); soundPaused = false; }
        if (soundPlaying && !voiceSource.isPlaying) soundPlaying = false;
        switch (phase)
        {
            case Phase.Sleeping:
                if (!welcomed)
                {
                    sleepElapsed += Time.deltaTime;
                    if (sleepElapsed >= initialSleepSeconds) Wake();
                }
                else if (recordingCaptured && !praised) Wake();
                break;
            case Phase.Waking:
                if (!Settled("Idle")) break;
                if (!welcomed) { PlayVoice(welcome); Pose("Talk", poseBlendSeconds); phase = Phase.Welcoming; }
                else StartSuccess();
                break;
            case Phase.Welcoming:
                if (soundPlaying) break;
                welcomed = true; SaveFlag(WelcomeKey);
                if (recordingCaptured && !praised) StartSuccess(); else ReturnToSleep();
                break;
            case Phase.Success:
                if (!Settled("Success") || rabbitAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime < repeatsThisTime) break;
                if (soundPlaying) { Pose("Idle", poseBlendSeconds); phase = Phase.PraiseTail; }
                else FinishPraise();
                break;
            case Phase.PraiseTail:
                if (!soundPlaying) FinishPraise();
                break;
            case Phase.ReturningToSleep:
                if (Settled("Sleep")) phase = Phase.Sleeping;
                break;
        }
    }
    private void Wake() { Pose("Idle", wakeBlendSeconds); phase = Phase.Waking; }
    private void StartSuccess()
    {
        repeatsThisTime = Mathf.Max(1, successRepeats);
        Pose("Success", poseBlendSeconds); PlayVoice(firstRecordingPraise); phase = Phase.Success;
    }
    private void FinishPraise() { praised = true; SaveFlag(PraiseKey); ReturnToSleep(); }
    private void ReturnToSleep() { Pose("Sleep", sleepBlendSeconds); phase = Phase.ReturningToSleep; }
    private void Pose(string name, float seconds) => rabbitAnimator.CrossFadeInFixedTime(
        "Base Layer." + name, Mathf.Max(0.05f, seconds), 0, 0f);
    private bool Settled(string name) => !rabbitAnimator.IsInTransition(0) &&
        rabbitAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash == Animator.StringToHash("Base Layer." + name);
    private void PlayVoice(Voice voice)
    {
        var clip = voice == null ? null : voice.Selected;
        soundPlaying = soundPaused = false;
        if (!clip) return;
        voiceSource.clip = clip; voiceSource.volume = Mathf.Clamp01(voiceVolume);
        voiceSource.Play(); soundPlaying = true;
    }
    private void Suspend()
    {
        if (soundPlaying && !soundPaused && voiceSource) { voiceSource.Pause(); soundPaused = true; }
        if (rabbitAnimator) rabbitAnimator.speed = 0f;
    }
    private void SetHidden(bool value)
    {
        if (hidden == value || visuals == null) return;
        hidden = value;
        if (value) Suspend();
        // Keep this small component active to detect return and receive recording events.
        for (int i = 0; i < visuals.Length; i++) if (visuals[i])
        { if (value) visualEnabled[i] = visuals[i].enabled; visuals[i].enabled = !value && visualEnabled[i]; }
        for (int i = 0; i < animators.Length; i++) if (animators[i])
        { if (value) animatorEnabled[i] = animators[i].enabled; animators[i].enabled = !value && animatorEnabled[i]; }
        for (int i = 0; i < legacyAnimations.Length; i++) if (legacyAnimations[i])
        { if (value) legacyEnabled[i] = legacyAnimations[i].enabled; legacyAnimations[i].enabled = !value && legacyEnabled[i]; }
        for (int i = 0; i < colliders.Length; i++) if (colliders[i])
        { if (value) colliderEnabled[i] = colliders[i].enabled; colliders[i].enabled = !value && colliderEnabled[i]; }
    }
    private void OnDisable()
    {
        if (voiceService) voiceService.RecordingCaptured -= OnRecordingCaptured;
        if (voiceSource) voiceSource.Stop();
        soundPlaying = soundPaused = false; phase = Phase.Sleeping; sleepElapsed = 0f;
        SetHidden(false);
        if (rabbitAnimator) rabbitAnimator.speed = 1f;
    }
    private void OnApplicationFocus(bool value) { focused = value; if (!value) Suspend(); }
    private void OnApplicationPause(bool value) { appPaused = value; if (value) Suspend(); }
}
