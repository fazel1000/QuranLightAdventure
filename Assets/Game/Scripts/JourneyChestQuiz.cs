using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GameCreator.Runtime.Characters;

[DisallowMultipleComponent]
public sealed class JourneyChestQuiz : MonoBehaviour
{
    [Range(1, 10)] public int chestNumber = 1;
    public Animator chestAnimator;
    public GameObject lightFx;
    [Min(0.1f)] public float interactionDistance = 5f;
    public JourneyMenuController menu;
    public Transform player;
    public Camera interactionCamera;
    public JourneyChestPanel quizPanel;
    public TextAsset questionBank;
    [Min(0f)] public float afterOpeningDelay = 0.25f;
    public bool Completed { get; private set; }
    public static bool IsBusy => active != null;
    private static JourneyChestQuiz active;
    private bool running, savedControl;
    private Character character;
    private JourneyChestQuestionBank bank;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { active = null; }
    private void Awake()
    {
        if (!chestAnimator) chestAnimator = GetComponentInChildren<Animator>(true);
        if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include);
        if (!player)
            foreach (var candidate in FindObjectsByType<Character>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (candidate.IsPlayer) { player = candidate.transform; break; }
        if (player) character = player.GetComponent<Character>();
        if (!quizPanel) quizPanel = FindFirstObjectByType<JourneyChestPanel>(FindObjectsInactive.Include);
        SetEffects(false);
    }
    private string CompletionKey => JourneyPlayProgress.Key(gameObject.scene, "Chest." + chestNumber);

    private void OnEnable()
    {
        Completed = PlayerPrefs.GetInt(CompletionKey, 0) == 1;
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (!chestAnimator) return;
        chestAnimator.enabled = true;
        chestAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        int state = Animator.StringToHash(Completed ? "Base Layer.Opening" : "Base Layer.Closed");
        if (chestAnimator.HasState(0, state))
        {
            chestAnimator.Play(state, 0, Completed ? 1f : 0f);
            chestAnimator.Update(0f);
        }
        chestAnimator.enabled = false;
    }
    private bool CanOpen => !Completed && !IsBusy && !JourneyRadialMenu.IsOpen && !JourneyFlyingCarpet.IsRiding &&
        !LightBrushPuzzle.IsMovementBlocked && player && (!menu || menu.IsGameplayActive) &&
        (player.position - transform.position).sqrMagnitude <= interactionDistance * interactionDistance;
    private void Update()
    {
        if (!CanOpen) return;
        Vector2 point;
        if (Input.touchCount > 0)
        {
            var touch = Input.GetTouch(0);
            if (touch.phase != TouchPhase.Began) return;
            point = touch.position;
        }
        else { if (!Input.GetMouseButtonDown(0)) return; point = Input.mousePosition; }
        if (IsOverButton(point)) return;
        if (!interactionCamera) interactionCamera = Camera.main;
        if (interactionCamera && Physics.Raycast(interactionCamera.ScreenPointToRay(point), out var hit,
            100f, ~0, QueryTriggerInteraction.Ignore) &&
            (hit.transform == transform || hit.transform.IsChildOf(transform))) TryOpen();
    }
    internal bool TryDesktopInteract(Vector2 point)
    {
        if (!CanOpen || JourneyRideSession.IsOccupied || IsOverButton(point)) return false;
        if (!interactionCamera) interactionCamera = Camera.main;
        if (!interactionCamera || !Physics.Raycast(interactionCamera.ScreenPointToRay(point), out var hit,
            100f, ~0, QueryTriggerInteraction.Ignore) ||
            (hit.transform != transform && !hit.transform.IsChildOf(transform))) return false;
        TryOpen();
        return true;
    }
    // Transparent camera drag surfaces must not block world interactions.
    private bool IsOverButton(Vector2 point)
    {
        if (!EventSystem.current) return false;
        uiHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, uiHits);
        foreach (var hit in uiHits)
            if (hit.module is GraphicRaycaster && hit.gameObject.GetComponentInParent<Selectable>()) return true;
        return false;
    }
    public void TryOpen()
    {
        if (!CanOpen) return;
        if (!quizPanel || !quizPanel.IsConfigured || !chestAnimator || !questionBank || chestNumber < 1 || chestNumber > 10)
        { Debug.LogError("Run Quran Kids > Chests > Setup Ten Question Chests and save the scene.", this); return; }
        foreach (string state in new[] { "Closed", "Start", "Shake", "Opening" })
            if (!chestAnimator.HasState(0, Animator.StringToHash("Base Layer." + state)))
            { Debug.LogError("Question Chest controller is missing state: " + state, this); return; }
        if (!JourneyChestQuestionBank.TryLoad(questionBank, out bank)) return;
        active = this; running = true;
        if (character) { savedControl = character.Player.IsControllable; character.Player.IsControllable = false; }
        quizPanel.PlayChestClick();
        StartCoroutine(OpenSequence());
    }
    private IEnumerator OpenSequence()
    {
        chestAnimator.enabled = true; chestAnimator.speed = 1f;
        chestAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        yield return PlayState("Start");
        yield return PlayState("Shake");
        yield return PlayState("Opening");
        chestAnimator.enabled = false;
        SetEffects(true);
        yield return new WaitForSeconds(afterOpeningDelay);
        // Do not open over the main/settings menu if the player opened it mid-animation.
        while (menu && !menu.IsGameplayActive) yield return null;
        quizPanel.Show(this, bank, chestNumber);
    }
    private IEnumerator PlayState(string state)
    {
        int hash = Animator.StringToHash("Base Layer." + state);
        chestAnimator.Play(hash, 0, 0f); chestAnimator.Update(0f);
        do { yield return null; }
        while (chestAnimator && (chestAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash != hash ||
            chestAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f));
    }
    private void SetEffects(bool value)
    {
        // Also clear legacy embedded particles, not only the assigned FX root.
        if (!value)
            foreach (var particle in GetComponentsInChildren<ParticleSystem>(true))
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (!lightFx) return;
        lightFx.SetActive(value);
        foreach (var ps in lightFx.GetComponentsInChildren<ParticleSystem>(true))
            if (value) ps.Play(false);
            else ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
    }
    // Commit at answer ten, before the result delay or panel fade can be interrupted.
    internal void MarkCompleted()
    {
        if (!running || Completed) return;
        Completed = true;
        PlayerPrefs.SetInt(CompletionKey, 1);
        PlayerPrefs.Save();
    }

    public void FinishQuiz()
    {
        Release();
        if (isActiveAndEnabled) ApplyPose();
    }
    private void Release()
    {
        if (!running) return;
        if (character) character.Player.IsControllable = savedControl;
        if (active == this) active = null;
        running = false; SetEffects(false);
    }
    private void OnDisable()
    {
        StopAllCoroutines();
        if (quizPanel) quizPanel.Cancel(this);
        if (chestAnimator) chestAnimator.enabled = false;
        Release();
    }
}
