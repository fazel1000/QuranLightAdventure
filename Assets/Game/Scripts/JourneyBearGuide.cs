using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class JourneyBearGuide : MonoBehaviour
{
    [Serializable]
    public sealed class Voice
    {
        public AudioClip persian;
        public AudioClip english;
        public AudioClip arabic;
        public AudioClip Selected => JourneyLocalization.Language == 1 ? english :
            JourneyLocalization.Language == 2 ? arabic : persian;
    }

    [Header("Scene references")]
    public Animator bearAnimator;
    public Transform player;
    public Camera interactionCamera;
    public JourneyMenuController menu;
    public CardGameManager matchingPuzzle;
    public AudioSource voiceSource;
    [Header("Distances and timing")]
    [Min(0.1f)] public float wakeDistance = 10f;
    [Min(0.1f)] public float clickDistance = 10f;
    [Header("Animation blending (seconds)")]
    [Min(0.1f)] public float wakeBlendSeconds = 1.5f;
    [Min(0.05f)] public float poseBlendSeconds = 0.35f;
    [Tooltip("Pause after the Sleep-to-Idle blend finishes, before the greeting.")]
    [Min(0f)] public float greetingDelay = 0.4f;
    [Min(0f)] public float praiseDelay = 1f;
    [Min(1f)] public float tapSlopPixels = 24f;
    [Header("Greeting - Persian / English / Arabic")]
    public Voice greeting = new Voice();
    [Header("Puzzle explanation - Persian / English / Arabic")]
    public Voice explanation = new Voice();
    [Header("Puzzle completed - Persian / English / Arabic")]
    public Voice praise = new Voice();
    [Range(0f, 1f)] public float voiceVolume = 1f;

    private const int NoPointer = int.MinValue, MousePointer = -1;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private bool awakeBear, greeted, praised, speaking, pausedVoice;
    private bool focused = true, appPaused, cancelledTap;
    private bool waking, celebrating;
    private float wakeElapsed, completionElapsed;
    private int activePointer = NoPointer;
    private Vector2 pressPosition;
    private bool WorldAllowed => focused && !appPaused && !AudioListener.pause && Time.timeScale > 0f &&
        (!menu || menu.IsGameplayActive) &&
        !JourneyRadialMenu.IsOpen && !LightBrushPuzzle.IsMovementBlocked;
    private bool GameplayAllowed => WorldAllowed && !JourneyRideSession.IsOccupied;

    private void Awake()
    {
        if (!bearAnimator) bearAnimator = GetComponentInChildren<Animator>(true);
        if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include);
        if (!player)
            foreach (var character in FindObjectsByType<GameCreator.Runtime.Characters.Character>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (character.IsPlayer && character.gameObject.scene == gameObject.scene) { player = character.transform; break; }
        if (!voiceSource) voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false; voiceSource.loop = false;
        voiceSource.spatialBlend = 0f; // Clearly audible even while the player faces the cards.
        voiceSource.Stop();
        if (!bearAnimator || !matchingPuzzle)
        { Debug.LogError("Bear Guide: run Quran Kids > Bear > Setup Matching Card Guide.", this); enabled = false; return; }
        foreach (string state in new[] { "Sleep", "Idle", "Talk", "Success" })
            if (!bearAnimator.HasState(0, Animator.StringToHash("Base Layer." + state)))
            { Debug.LogError("Bear Guide controller is missing " + state + ". Run setup again.", this); enabled = false; return; }
        bearAnimator.applyRootMotion = false;
        bearAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    }
    private void OnEnable()
    {
        if (bearAnimator)
        {
            bearAnimator.speed = 1f;
            bearAnimator.Play(awakeBear ? "Base Layer.Idle" : "Base Layer.Sleep", 0, 0f);
        }
    }
    private void Pose(string name, float blendSeconds = -1f)
    {
        if (bearAnimator) bearAnimator.CrossFadeInFixedTime("Base Layer." + name,
            Mathf.Max(0.05f, blendSeconds < 0f ? poseBlendSeconds : blendSeconds), 0, 0f);
    }
    private bool HasSettledIn(string name) => bearAnimator && !bearAnimator.IsInTransition(0) &&
        bearAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash == Animator.StringToHash("Base Layer." + name);
    private void LateUpdate()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if (!player || !GameplayAllowed || JourneyGraphicsSettings.Distant(transform.position, 30f)) return;
        if (!awakeBear && !waking && !speaking && !celebrating) return;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f) return;

        Quaternion facing = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = waking
            ? Quaternion.RotateTowards(transform.rotation, facing,
                180f * Time.deltaTime / Mathf.Max(0.1f, wakeBlendSeconds))
            : facing;
    }

    private void Update()
    {
        if (JourneyPerformanceMonitor.AnimalsPaused) return;
        if (JourneyGraphicsSettings.Distant(transform.position, 30f)) { Suspend(); return; }
        if (!GameplayAllowed)
        {
            Suspend();
            if (JourneyRideSession.IsOccupied && WorldAllowed && bearAnimator) bearAnimator.speed = 1f;
            return;
        }
        if (bearAnimator) bearAnimator.speed = 1f;
        if (pausedVoice) { voiceSource.UnPause(); pausedVoice = false; }
        if (speaking && !voiceSource.isPlaying) { speaking = false; Pose("Idle"); }
        if (matchingPuzzle && matchingPuzzle.IsComplete) completionElapsed += Time.deltaTime;
        if (!awakeBear)
        {
            if (!InRange(wakeDistance)) return;
            awakeBear = true; waking = true; wakeElapsed = 0f;
            Pose("Idle", Mathf.Max(0.1f, wakeBlendSeconds));
            return;
        }
        if (waking)
        {
            // Never interrupt the long wake-up blend with the greeting's Talk state.
            if (!HasSettledIn("Idle")) return;
            waking = false;
        }
        if (!greeted)
        {
            wakeElapsed += Time.deltaTime;
            if (wakeElapsed < greetingDelay) return;
            greeted = true; Speak(greeting); return;
        }
        if (celebrating)
        {
            CancelTap();
            // Wait for one full Success clip, not an estimated number of seconds.
            if (!HasSettledIn("Success") || bearAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f) return;
            celebrating = false; praised = true;
            Speak(praise); // Talk + localized voice, then Idle when the voice ends.
            return;
        }
        if (!praised && matchingPuzzle && matchingPuzzle.IsComplete && !speaking && completionElapsed >= praiseDelay)
        {
            // Wait for this puzzle's success effect; don't overlap its feedback.
            if (matchingPuzzle.AudioMusic && matchingPuzzle.AudioMusic.isPlaying) return;
            celebrating = true; Pose("Success"); CancelTap(); return;
        }
        if (speaking || !InRange(clickDistance)) { CancelTap(); return; }
        ReadTap();
    }
    private bool InRange(float distance) => player &&
        (player.position - transform.position).sqrMagnitude <= distance * distance;
    private void Speak(Voice voice)
    {
        AudioClip clip = voice == null ? null : voice.Selected;
        if (!clip) { Pose("Idle"); return; } // Empty fields are optional; no wrong-language fallback.
        voiceSource.clip = clip; voiceSource.volume = Mathf.Clamp01(voiceVolume);
        voiceSource.Play(); speaking = true; Pose("Talk"); CancelTap();
    }
    private void ReadTap()
    {
        bool touchUsed = false, observedPointer = false;
        if (Touchscreen.current != null)
            foreach (var touch in Touchscreen.current.touches)
            {
                bool held = touch.press.isPressed, released = touch.press.wasReleasedThisFrame;
                if (!held && !released) continue;
                touchUsed = true;
                int id = touch.touchId.ReadValue(); Vector2 position = touch.position.ReadValue();
                if (touch.press.wasPressedThisFrame) BeginTap(id, position);
                if (activePointer != id) continue;
                observedPointer = true; ContinueTap(position);
                if (released) EndTap(id, position);
            }
        if (activePointer != NoPointer && activePointer != MousePointer && !observedPointer) CancelTap();
        var mouse = Mouse.current;
        if (touchUsed || mouse == null) { if (activePointer == MousePointer) CancelTap(); return; }
        Vector2 mousePosition = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame) BeginTap(MousePointer, mousePosition);
        if (activePointer != MousePointer) return;
        ContinueTap(mousePosition);
        if (mouse.leftButton.wasReleasedThisFrame) EndTap(MousePointer, mousePosition);
        else if (!mouse.leftButton.isPressed) CancelTap();
    }
    private void BeginTap(int pointer, Vector2 position)
    {
        if (speaking || activePointer != NoPointer || IsOverUI(position) || !HitBear(position)) return;
        activePointer = pointer; pressPosition = position; cancelledTap = false;
    }
    private void ContinueTap(Vector2 position)
    { if ((position - pressPosition).sqrMagnitude > tapSlopPixels * tapSlopPixels) cancelledTap = true; }
    private void EndTap(int pointer, Vector2 position)
    {
        if (activePointer != pointer) return;
        bool valid = !cancelledTap && !IsOverUI(position) && HitBear(position);
        CancelTap();
        if (valid && !speaking && GameplayAllowed && InRange(clickDistance)) Speak(explanation);
    }
    private void CancelTap() { activePointer = NoPointer; cancelledTap = false; }
    private bool HitBear(Vector2 position)
    {
        var camera = interactionCamera ? interactionCamera : Camera.main;
        if (!camera) return false;
        // Ignore the player's body but preserve occlusion by walls and other props.
        var hits = Physics.RaycastAll(camera.ScreenPointToRay(position), 100f, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity; Transform target = null;
        foreach (var hit in hits)
        {
            if (player && hit.transform.IsChildOf(player)) continue;
            if (hit.distance >= nearest) continue;
            nearest = hit.distance; target = hit.transform;
        }
        return target && (target == transform || target.IsChildOf(transform));
    }
    private bool IsOverUI(Vector2 position)
    {
        if (!EventSystem.current) return false;
        uiHits.Clear(); EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, uiHits);
        foreach (var hit in uiHits)
            if (hit.module is GraphicRaycaster && (hit.gameObject.GetComponentInParent<Selectable>() ||
                hit.gameObject.GetComponentInParent<GameCreator.Runtime.Common.TTouchStick>())) return true;
        return false;
    }
    private void OnDisable()
    {
        if (voiceSource) voiceSource.Stop();
        speaking = pausedVoice = waking = celebrating = false; CancelTap();
        if (bearAnimator) { bearAnimator.speed = 1f; Pose(awakeBear ? "Idle" : "Sleep"); }
    }
    private void Suspend()
    {
        CancelTap();
        if (speaking && !pausedVoice && voiceSource) { voiceSource.Pause(); pausedVoice = true; }
        if (bearAnimator) bearAnimator.speed = 0f;
    }
    private void OnApplicationFocus(bool value) { focused = value; if (!value) Suspend(); }
    private void OnApplicationPause(bool value) { appPaused = value; if (value) Suspend(); }
}
