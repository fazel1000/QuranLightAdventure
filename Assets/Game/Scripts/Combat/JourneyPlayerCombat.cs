using System.Collections;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using RTLTMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class JourneyPlayerCombat : MonoBehaviour
{
    public const string LayerName = "Journey Sword Actions";
    public const string AttackState = "Journey Sword Actions.SwordAttack";
    [Header("Scene references")]
    public Character player;
    public Animator playerAnimator;
    public JourneyMenuController menu;
    public Transform startPoint;
    public JourneyStoneThrowController stoneController;
    public Button attackButton;
    [Min(0)] public int startingStarBalls = 100;
    [Header("Combat feedback and rewards")]
    [Min(0)] public int starsPerVictory = 2, ballsPerVictory = 4;
    [Range(.1f,.8f)] public float perfectBlockSeconds = .36f;
    [Range(0,1)] public float combatVolume = .65f;
    public bool combatHaptics = true;
    public AudioClip ballWhoosh, ballImpact, preciseHit, perfectReturn, victoryChime;
    internal JourneyCombatHud Hud { get; private set; }
    float raisedAt;
    internal bool PerfectGuard => ShieldActive && Time.time-raisedAt <= perfectBlockSeconds;
    private JourneyStarBall starBall;
    private JourneyNoorPulse noorPulse;
    internal Component RangedItem => noorPulse && noorPulse.Equipped ? (Component)noorPulse :
        starBall && starBall.Equipped ? starBall : null;
    internal bool SharedSight => noorPulse && noorPulse.isActiveAndEnabled && noorPulse.HasSight;
    internal void CombatHit(JourneySkeletonEnemy enemy, bool bonus)
    {
        int stars=0, balls=0;
        if (enemy.IsDead)
        {
            stars=Mathf.Max(0,starsPerVictory);
            if (stars>0)
            {
                var score=FindFirstObjectByType<LightBrushPuzzle>(FindObjectsInactive.Include);
                if (score) score.AddCoins(stars); else JourneyCoinWallet.Add(stars);
            }
            if (starBall) balls=starBall.Restock(ballsPerVictory);
        }
        if (Hud) Hud.Hit(enemy,bonus,stars,balls);
    }
    [Tooltip("Hide attack and defense while picking up, holding or throwing a stone.")]
    public bool hideCombatButtonsWhileUsingStone = true;
    private sealed class HiddenButton
    {
        public CanvasGroup group;
        public float alpha;
        public bool blocksRaycasts;
    }
    private readonly Dictionary<Button, HiddenButton> hiddenStoneButtons = new Dictionary<Button, HiddenButton>();
    public const string DefenseState = "Journey Sword Actions.ShieldBlock";
    [Header("Shield defense")]
    public Button defendButton;
    public BoxCollider shieldHitbox;
    [Tooltip("The Player's body collider / CharacterController, not the shield.")]
    public Collider bodyHitbox;
    [Min(0.1f)] public float defenseSpeed = 0.65f;
    [Range(0f, 1f)] public float defenseStart = 0.15f;
    [Range(0f, 1f)] public float defenseEnd = 0.85f;
    [Min(0f)] public float defenseCooldown = 0.15f;
    [Header("Hold shield: raise, hold pose, lower on release")]
    [Range(0.1f, 0.9f)] public float defenseHoldPose = 0.5f;
    [Min(0.05f)] public float defenseRaiseSeconds = 0.25f;
    [Min(0.05f)] public float defenseLowerSeconds = 0.2f;
    public AudioClip shieldBlockSound;
    public UnityEvent onShieldBlock = new UnityEvent();
    public bool IsDefending { get; private set; }
    private bool defenseReady;
    private float nextDefenseAt;
    private int defenseRequestFrame;
    private bool defenseHeld;
    private float defensePose, automaticDefenseRelease = float.PositiveInfinity;
    public bool ShieldActive
    {
        get
        {
            if (!IsDefending || !defenseHeld || !GameplayActive || playerAnimator == null ||
                playerAnimator.runtimeAnimatorController != expectedController ||
                !playerAnimator.isActiveAndEnabled || Time.frameCount <= defenseRequestFrame ||
                shieldHitbox == null || !shieldHitbox.enabled || !shieldHitbox.gameObject.activeInHierarchy) return false;
            var state = playerAnimator.GetCurrentAnimatorStateInfo(layer);
            return state.IsName(DefenseState) && state.normalizedTime >= defenseStart &&
                state.normalizedTime <= Mathf.Max(defenseStart, defenseEnd);
        }
    }
    [Header("Health UI")]
    public Image healthFill;
    public RTLTextMeshPro healthPercentText;
    [Min(1)] public int maximumHealth = 100;
    [Min(0f)] public float hitInvulnerability = 0.45f;
    [Min(0f)] public float respawnInvulnerability = 2f;
    [Header("Cinematic revival")]
    [Min(5f)] public float nearbyRespawnDistance = 35f;
    [Min(.2f)] public float fallSeconds = 1.15f;
    [Min(.1f)] public float blackoutSeconds = 1.4f;
    [Min(.1f)] public float getUpSeconds = 2.35f;
    [Min(.1f)] public float revealSeconds = 0.85f;
    [Header("Sword - hit timing is normalized clip time")]
    [Min(0.1f)] public float attackSpeed = 1f;
    [Range(0f, 1f)] public float hitWindowStart = 0.3f;
    [Range(0f, 1f)] public float hitWindowEnd = 0.6f;
    [Min(0.1f)] public float swordReach = 2f;
    [Range(10f, 180f)] public float swordArc = 110f;
    [Tooltip("Offset above the Game Creator Player root (usually already at capsule centre).")]
    [Min(0f)] public float hitHeight = 0.3f;
    [Min(0f)] public float attackCooldown = 0.15f;
    [Tooltip("Solid walls and scenery. Keep terrain and walls included.")]
    public LayerMask obstructionLayers = ~0;
    [Header("Optional sounds and events")]
    public AudioSource effectsSource;
    public AudioClip swingSound, hurtSound;
    public UnityEvent<int> onHealthChanged = new UnityEvent<int>();
    public UnityEvent onRespawn = new UnityEvent();

    public int CurrentHealth { get; private set; }
    public bool IsAttacking { get; private set; }
    // World simulation must not depend on the on-foot combat component being enabled.
    public bool WorldGameplayActive => ready && !respawning && focused && !paused &&
        menu != null && menu.IsGameplayActive && Time.timeScale > 0f;
    public bool GameplayActive => ready && !respawning && !JourneyRideSession.IsOccupied && isActiveAndEnabled && focused && !paused && !JourneyRadialMenu.IsOpen &&
        menu != null && menu.IsGameplayActive && Time.timeScale > 0f;
    public Vector3 BodyPoint => player.transform.position;
    public Vector3 HitPoint => player.transform.position + Vector3.up * hitHeight;
    public Transform PlayerTransform => player.transform;
    public static bool IsMovementBlocked => IsRespawning || (activeAttacker != null && (activeAttacker.IsAttacking || activeAttacker.IsDefending));
    public static bool IsRespawning => activeRespawn != null;
    private static JourneyPlayerCombat activeRespawn;
    private bool respawning, savedRespawnControl, savedRespawnJump;
    private Coroutine reviveRoutine;
    private JourneyRespawnPresentation revival;
    private Animator revivalAnimator;
    private int revivalLayer = -1;
    public const string RevivalLayer = "Journey Revival";
    public const string RevivalState = "Journey Revival.Fall";
    private static JourneyPlayerCombat activeAttacker;
    private readonly HashSet<JourneySkeletonEnemy> hitThisSwing = new HashSet<JourneySkeletonEnemy>();
    private readonly RaycastHit[] sightHits = new RaycastHit[64];
    private int layer = -1;
    private int attackRequestFrame = -1;
    private bool ready, focused = true, paused, observedAttack;
    private float invulnerableUntil, nextAttackAt, attackStarted, previousAttackTime;
    private float environmentalProtectionUntil;
    private RuntimeAnimatorController expectedController;
    private JourneyEquipmentInventory equipment;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { activeAttacker = activeRespawn = null; }

    private void OnEnable()
    {
        if (attackButton != null) attackButton.onClick.AddListener(TryAttack);
        EnsureShieldHoldInput();
    }
    private void Start()
    {
        equipment = GetComponent<JourneyEquipmentInventory>();
        if (player == null) player = GetComponent<Character>();
        if (menu == null) menu = FindFirstObjectByType<JourneyMenuController>();
        if (player == null || playerAnimator == null || menu == null || startPoint == null || attackButton == null)
        { Fail("Assign Player, Player Animator, Menu, Start Point and Attack Button."); return; }
        if (!RebindCharacterAnimator(player.Animim.Animator != null ? player.Animim.Animator : playerAnimator))
        { Fail("Run Quran Kids > Setup Journey Combat using the player's current Animator."); return; }
        if (bodyHitbox == null) bodyHitbox = player.GetComponent<Collider>();
        defenseReady = defendButton != null && shieldHitbox != null && bodyHitbox != null &&
            playerAnimator.HasState(layer, Animator.StringToHash(DefenseState));
        if (defendButton != null && !defenseReady)
            Debug.LogWarning("Shield: assign body/shield colliders and run Setup Journey Shield.", this);
        CurrentHealth = Mathf.Max(1, maximumHealth);
        ready = true;
        Hud=gameObject.AddComponent<JourneyCombatHud>();
        Hud.Init(this);
        if (startingStarBalls > 0)
        {
            starBall = gameObject.AddComponent<JourneyStarBall>();
            starBall.Initialize(this, startingStarBalls);
        }
        if (gameObject.scene.name == JourneyNoorPulse.SceneName)
        {
            noorPulse = gameObject.AddComponent<JourneyNoorPulse>();
            noorPulse.Initialize(this, starBall);
        }
        RefreshHealth();
    }

    public bool RebindCharacterAnimator(Animator replacement)
    {
        EndDefense(); EndAttack(); playerAnimator = replacement;
        layer = replacement != null ? replacement.GetLayerIndex(LayerName) : -1;
        expectedController = replacement != null ? replacement.runtimeAnimatorController : null;
        ready = replacement != null && layer >= 0 && replacement.HasState(layer, Animator.StringToHash(AttackState)) &&
            player != null && menu != null && startPoint != null && attackButton != null;
        if (replacement != null) replacement.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        defenseReady = ready && defendButton != null && shieldHitbox != null && bodyHitbox != null && replacement.HasState(layer, Animator.StringToHash(DefenseState));
        return ready;
    }
    public void RefreshEquipmentReferences()
    {
        defenseReady = ready && defendButton != null && shieldHitbox != null && bodyHitbox != null &&
            playerAnimator != null && layer >= 0 && playerAnimator.HasState(layer, Animator.StringToHash(DefenseState));
        if (!defenseReady || shieldHitbox == null || !shieldHitbox.gameObject.activeInHierarchy) EndDefense();
    }
    private void EnsureShieldHoldInput()
    {
        if (defendButton == null) return;
        defendButton.onClick.RemoveListener(TryDefend);
        var input = defendButton.GetComponent<JourneyShieldHoldInput>();
        if (input == null) input = defendButton.gameObject.AddComponent<JourneyShieldHoldInput>();
        input.combat = this;
    }

    private void Update()
    {
        if (!ready) return;
        if (respawning) { if (attackButton) attackButton.interactable = false; if (defendButton) defendButton.interactable = false; return; }
        if (JourneyPlayerSwimming.IsSwimming) { EndDefense(); EndAttack(); }
        if (equipment != null && equipment.HasSwordItems && !equipment.HasVisibleSword) EndAttack();
        if (attackButton != null) attackButton.interactable = CanAttack();
        if (defendButton != null) defendButton.interactable = IsDefending || CanDefend();
        UpdateDefense();
        if (!IsAttacking) return;
        if (!GameplayActive || playerAnimator == null || !playerAnimator.isActiveAndEnabled ||
            playerAnimator.runtimeAnimatorController != expectedController)
        { EndAttack(); return; }
        // Wait for the Animator to evaluate this new playback request.
        if (Time.frameCount <= attackRequestFrame) return;
        AnimatorStateInfo state = playerAnimator.GetCurrentAnimatorStateInfo(layer);
        if (state.fullPathHash == Animator.StringToHash(AttackState))
        {
            observedAttack = true;
            float time = state.normalizedTime;
            // Also catches a hit window crossed between two frames at low frame rates.
            if (time >= hitWindowStart && previousAttackTime <= Mathf.Max(hitWindowStart, hitWindowEnd)) ApplySwordHits();
            previousAttackTime = time;
            playerAnimator.SetLayerWeight(layer, Mathf.Min(Mathf.Clamp01(time / 0.06f), Mathf.Clamp01((1f - time) / 0.08f)));
            if (time >= 1f) EndAttack();
        }
        else if (observedAttack || Time.time - attackStarted > 0.75f) EndAttack();
        // Covers a changed controller or a paused external animation graph.
        if (IsAttacking && Time.time - attackStarted > 15f) EndAttack();
    }

    private void LateUpdate()
    {
        bool hide = ready && hideCombatButtonsWhileUsingStone && stoneController != null &&
            stoneController.isActiveAndEnabled && stoneController.IsUsingStone;
        if (!hide) { RestoreStoneButtons(); return; }
        HideStoneButton(attackButton);
        HideStoneButton(defendButton);
    }
    private void HideStoneButton(Button button)
    {
        if (button == null) return;
        if (!hiddenStoneButtons.TryGetValue(button, out HiddenButton saved))
        {
            var group = button.GetComponent<CanvasGroup>();
            if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
            saved = new HiddenButton { group = group, alpha = group.alpha, blocksRaycasts = group.blocksRaycasts };
            hiddenStoneButtons.Add(button, saved);
        }
        if (saved.group == null) return;
        saved.group.alpha = 0f;
        saved.group.blocksRaycasts = false;
    }
    private void RestoreStoneButtons()
    {
        foreach (var saved in hiddenStoneButtons.Values)
        {
            if (saved.group == null) continue;
            saved.group.alpha = saved.alpha;
            saved.group.blocksRaycasts = saved.blocksRaycasts;
        }
        hiddenStoneButtons.Clear();
    }

    private bool CanAttack()
    {
        if (starBall && starBall.Equipped) return false;
        if (noorPulse && noorPulse.Equipped) return false;
        return GameplayActive && !JourneyPlayerSwimming.IsSwimming && !IsAttacking && !IsDefending && Time.time >= nextAttackAt &&
            (equipment == null || !equipment.HasSwordItems || equipment.HasVisibleSword) &&
            !LightBrushPuzzle.IsMovementBlocked && !JourneyVoiceBoard.IsPointerCaptured &&
            (stoneController == null || !stoneController.IsUsingStone) &&
            playerAnimator != null && playerAnimator.isActiveAndEnabled &&
            playerAnimator.runtimeAnimatorController == expectedController && playerAnimator.speed > 0f;
    }

    public void TryAttack()
    {
        if (!CanAttack()) return;
        IsAttacking = true;
        activeAttacker = this;
        observedAttack = false;
        previousAttackTime = 0f;
        hitThisSwing.Clear();
        attackStarted = Time.time;
        attackRequestFrame = Time.frameCount;
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.RefreshPuzzleInput();
        playerAnimator.SetFloat("JourneySwordSpeed", Mathf.Max(0.1f, attackSpeed));
        // Restart directly: self-crossfade can expose the finished previous state.
        // Update blends the layer weight at the beginning and end of the clip.
        playerAnimator.SetLayerWeight(layer, 0f);
        playerAnimator.Play(AttackState, layer, 0f);
        if (effectsSource != null && swingSound != null) effectsSource.PlayOneShot(swingSound);
    }

    private bool CanDefend()
    {
        if (starBall && starBall.Throwing) return false;
        return defenseReady && GameplayActive && !JourneyPlayerSwimming.IsSwimming && !IsAttacking && !IsDefending && Time.time >= nextDefenseAt &&
            !LightBrushPuzzle.IsMovementBlocked && !JourneyVoiceBoard.IsPointerCaptured &&
            (stoneController == null || !stoneController.IsUsingStone) && playerAnimator != null &&
            playerAnimator.isActiveAndEnabled && playerAnimator.speed > 0f &&
            playerAnimator.runtimeAnimatorController == expectedController && shieldHitbox != null &&
            shieldHitbox.enabled && shieldHitbox.gameObject.activeInHierarchy;
    }

    public void TryDefend()
    {
        // Compatibility for an external tap event; the held Button uses Begin/Release.
        if (BeginDefenseHold()) automaticDefenseRelease = Time.time + defenseRaiseSeconds + 0.1f;
    }
    public bool BeginDefenseHold()
    {
        if (!CanDefend()) return false;
        IsDefending = true;
        raisedAt = Time.time;
        defenseHeld = true; defensePose = 0f; automaticDefenseRelease = float.PositiveInfinity;
        activeAttacker = this;
        defenseRequestFrame = Time.frameCount;
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.RefreshPuzzleInput();
        playerAnimator.SetFloat("JourneyShieldSpeed", 0f);
        playerAnimator.SetLayerWeight(layer, 0f);
        playerAnimator.Play(DefenseState, layer, 0f);
        return true;
    }
    public void ReleaseDefenseHold() { defenseHeld = false; automaticDefenseRelease = float.PositiveInfinity; }

    private void UpdateDefense()
    {
        if (!IsDefending) return;
        if (!GameplayActive || playerAnimator == null || !playerAnimator.isActiveAndEnabled ||
            playerAnimator.runtimeAnimatorController != expectedController)
        { EndDefense(); return; }
        if (Time.time >= automaticDefenseRelease) defenseHeld = false;
        float hold = Mathf.Clamp(defenseHoldPose, Mathf.Clamp01(defenseStart + 0.01f), Mathf.Max(defenseStart + 0.01f, defenseEnd));
        float seconds = defenseHeld ? defenseRaiseSeconds : defenseLowerSeconds;
        float next = Mathf.MoveTowards(defensePose, defenseHeld ? hold : 0f,
            Time.deltaTime * hold * Mathf.Max(0.1f, defenseSpeed) / (0.65f * Mathf.Max(0.05f, seconds)));
        playerAnimator.SetFloat("JourneyShieldSpeed", 0f);
        if (!Mathf.Approximately(next, defensePose) || Time.frameCount <= defenseRequestFrame + 1)
            playerAnimator.Play(DefenseState, layer, next);
        defensePose = next;
        playerAnimator.SetLayerWeight(layer, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(defensePose / 0.08f)));
        if (!defenseHeld && defensePose <= 0.0001f) EndDefense();
    }

    private void EndDefense()
    {
        if (!IsDefending) return;
        if (playerAnimator != null && playerAnimator.runtimeAnimatorController == expectedController && layer >= 0)
        {
            playerAnimator.SetFloat("JourneyShieldSpeed", Mathf.Max(0.1f, defenseSpeed));
            playerAnimator.SetLayerWeight(layer, 0f);
        }
        defenseHeld = false; defensePose = 0f; automaticDefenseRelease = float.PositiveInfinity;
        IsDefending = false;
        if (activeAttacker == this) activeAttacker = null;
        nextDefenseAt = Time.time + Mathf.Max(0f, defenseCooldown);
        JourneyMovementSettings.RefreshPuzzleInput();
    }

    public void NotifyShieldBlock()
    {
        if (effectsSource != null && shieldBlockSound != null) effectsSource.PlayOneShot(shieldBlockSound);
        onShieldBlock?.Invoke();
    }

    private void ApplySwordHits()
    {
        Vector3 forward = playerAnimator.transform.forward;
        forward.y = 0f;
        foreach (JourneySkeletonEnemy enemy in JourneySkeletonEnemy.ActiveEnemies)
        {
            if (enemy == null || enemy.IsDead || hitThisSwing.Contains(enemy)) continue;
            Vector3 delta = enemy.HitPoint - HitPoint;
            if (delta.sqrMagnitude > swordReach * swordReach) continue;
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.001f && Vector3.Angle(forward, delta) > swordArc * 0.5f) continue;
            if (!HasClearLine(HitPoint, enemy.HitPoint, enemy.transform)) continue;
            hitThisSwing.Add(enemy);
            enemy.ReceiveSwordHit(this);
        }
    }

    // Shared by both sides: skip their own colliders, but never hit through scenery.
    public bool HasClearLine(Vector3 from, Vector3 to, Transform enemyRoot)
    {
        Vector3 direction = to - from;
        float distance = direction.magnitude;
        if (distance < 0.001f) return true;
        int count = Physics.RaycastNonAlloc(from, direction / distance, sightHits, distance,
            obstructionLayers, QueryTriggerInteraction.Ignore);
        if (count == sightHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Transform hit = sightHits[i].transform;
            if (hit.IsChildOf(player.transform) || hit.IsChildOf(enemyRoot)) continue;
            return false;
        }
        return true;
    }

    public void TakeDamage(int damage)
    {
        if (!GameplayActive || damage <= 0 || Time.time < invulnerableUntil) return;
        CurrentHealth = Mathf.Max(0, CurrentHealth - damage);
        invulnerableUntil = Time.time + Mathf.Max(0f, hitInvulnerability);
        if (effectsSource != null && hurtSound != null) effectsSource.PlayOneShot(hurtSound);
        RefreshHealth();
        if (CurrentHealth == 0) Respawn();
    }

    public void TakeDrowningDamage(int damage, Transform drowningRespawnPoint)
    {
        // Holding the radial menu and ordinary hit immunity must not stop drowning.
        if (!WorldGameplayActive || damage <= 0 || Time.time < environmentalProtectionUntil) return;
        CurrentHealth = Mathf.Max(0, CurrentHealth - damage);
        if (effectsSource != null && hurtSound != null) effectsSource.PlayOneShot(hurtSound);
        RefreshHealth();
        if (CurrentHealth == 0) Respawn(drowningRespawnPoint);
    }

    public void TryRespawnFromPit(JourneyPitHazard pit)
    {
        if (!pit || !WorldGameplayActive || respawning || CurrentHealth <= 0) return;
        CurrentHealth = 0;
        RefreshHealth();
        // Use the exact same fade, recovery animation, health restoration
        // and respawn callbacks as an ordinary combat death.
        Respawn(pit.escapePoint);
    }

    private void Respawn(Transform respawnOverride = null)
    {
        if (respawning) return;
        respawning = true;
        activeRespawn = this;
        EndDefense(); EndAttack();
        if (stoneController) stoneController.CancelForRespawn();
        var swimming = player.GetComponent<JourneyPlayerSwimming>();
        if (swimming) swimming.ResetForRespawn();
        savedRespawnControl = player.Player.IsControllable;
        savedRespawnJump = player.Motion.CanJump;
        player.Player.IsControllable = false;
        player.Motion.CanJump = false;
        player.Motion.StopToDirection(1);
        player.Driver.ResetVerticalVelocity();
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.RefreshPuzzleInput();
        revival = new JourneyRespawnPresentation(transform);
        revivalAnimator = playerAnimator;
        revivalLayer = revivalAnimator ? revivalAnimator.GetLayerIndex(RevivalLayer) : -1;
        if (revivalLayer >= 0 && !revivalAnimator.HasState(revivalLayer, Animator.StringToHash(RevivalState))) revivalLayer = -1;
        if (revivalLayer < 0) Debug.LogWarning("Run Quran Kids > Player > Install Cinematic Revival and Chest Contrast.", this);
        reviveRoutine = StartCoroutine(RevivalSequence(player.Feet, player.transform.rotation, respawnOverride));
    }

    private IEnumerator RevivalSequence(Vector3 deathFeet, Quaternion facing, Transform respawnOverride)
    {
        float duration = Mathf.Max(.2f, fallSeconds);
        // Hold the full-body layer in a sampled, non-looping fall pose.
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / duration);
            RevivalPose(Mathf.SmoothStep(0f, .999f, p), Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p * 6f)));
            revival.Fade(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - .2f) / .8f)));
            yield return null;
        }
        RevivalPose(.999f, 1f); revival.Fade(1f);

        // Move only after the screen is fully black. Prefer dry, clear ground
        // in a 30–40 m ring; keep the authored shoreline/start as last-resort fallbacks.
        Vector3 destination;
        Quaternion rotation = facing;
        var pit = JourneyPitHazard.FindBlocking(deathFeet, gameObject.scene);
        Vector3 searchOrigin = deathFeet;
        float distance = nearbyRespawnDistance;
        if (pit)
        {
            searchOrigin = pit.Center;
            searchOrigin.y = pit.rimHeight + 1f;
            distance = Mathf.Max(distance, pit.ExclusionRadius + 6f);
        }
        if (!JourneyRespawnPresentation.TryNearby(player, searchOrigin, distance, gameObject.scene, out destination))
        {
            // The pit's authored exit is preferred over the ordinary start.
            Transform fallback = pit && pit.escapePoint ? pit.escapePoint : respawnOverride;
            if (!fallback || JourneyPitHazard.FindBlocking(fallback.position, gameObject.scene)) fallback = startPoint;
            // Validate the exit again at runtime (the terrain or props may
            // have changed). If no local exit is valid, use the original start.
            if (fallback && fallback != startPoint && pit &&
                !JourneyRespawnPresentation.TryNearby(player, fallback.position, 5f, gameObject.scene, out destination))
                fallback = startPoint;
            else if (fallback && fallback != startPoint && pit)
            {
                rotation = fallback.rotation;
                fallback = null; // validated nearby point is already assigned
            }
            if (fallback)
            {
                destination = fallback.position; rotation = fallback.rotation;
            }
        }
        if (JourneyPitHazard.FindBlocking(destination, gameObject.scene))
        {
            // An authored fallback inside a pit is invalid, even if manually
            // moved there. Search a much wider ring before restoring control.
            var blocked = JourneyPitHazard.FindBlocking(destination, gameObject.scene);
            Vector3 center = blocked.Center; center.y = blocked.rimHeight + 1f;
            if (!JourneyRespawnPresentation.TryNearby(player, center,
                blocked.ExclusionRadius + 35f, gameObject.scene, out destination))
            {
                // The original start in this scene is outside the pit.
                destination = startPoint.position; rotation = startPoint.rotation;
            }
        }
        foreach (JourneySkeletonEnemy enemy in JourneySkeletonEnemy.ActiveEnemies)
            if (enemy != null) enemy.ReturnHome();
        var swimming = player.GetComponent<JourneyPlayerSwimming>();
        if (swimming) swimming.ResetForRespawn();
        player.Driver.SetPosition(destination);
        player.Driver.SetRotation(rotation);
        player.Driver.ResetVerticalVelocity();
        CurrentHealth = Mathf.Max(1, maximumHealth);
        RefreshHealth();
        onRespawn?.Invoke();
        // Keep the camera's relocation hidden and the player on the ground.
        float hold = Mathf.Max(.1f, blackoutSeconds);
        for (float t = 0f; t < hold; t += Time.unscaledDeltaTime)
        {
            RevivalPose(.999f, 1f);
            yield return null;
        }

        float rise = Mathf.Max(.1f, getUpSeconds);
        float reveal = Mathf.Max(.1f, revealSeconds);
        // A brief view of the resting pose before the character rises.
        for (float t = 0f; t < .3f; t += Time.unscaledDeltaTime)
        {
            revival.Fade(1f - .25f * Mathf.SmoothStep(0f, 1f, t / .3f));
            RevivalPose(.999f, 1f);
            yield return null;
        }
        for (float t = 0f; t < rise; t += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(t / rise);
            revival.Fade(.75f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / reveal))));
            RevivalPose(Mathf.Lerp(.999f, 0f, Mathf.SmoothStep(0f, 1f, p)), 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - .83f) / .17f)));
            yield return null;
        }
        reviveRoutine = null;
        FinishRevival();
    }

    private void RevivalPose(float normalized, float weight)
    {
        if (!revivalAnimator || revivalLayer < 0 || !revivalAnimator.isActiveAndEnabled || revivalLayer >= revivalAnimator.layerCount) return;
        // The layer's state speed is zero, so sampling it also works during frame stalls.
        revivalAnimator.Play(RevivalState, revivalLayer, normalized);
        revivalAnimator.SetLayerWeight(revivalLayer, weight);
    }

    private void FinishRevival()
    {
        if (!respawning) return;
        if (revivalAnimator && revivalLayer >= 0 && revivalLayer < revivalAnimator.layerCount)
            revivalAnimator.SetLayerWeight(revivalLayer, 0f);
        revivalAnimator = null; revivalLayer = -1;
        revival?.Dispose(); revival = null;
        respawning = false;
        if (activeRespawn == this) activeRespawn = null;
        if (player)
        {
            player.Motion.CanJump = savedRespawnJump;
            player.Player.IsControllable = savedRespawnControl && (!menu || menu.IsGameplayActive);
            player.Motion.StopToDirection(1);
            player.Driver.ResetVerticalVelocity();
        }
        CurrentHealth = Mathf.Max(1, maximumHealth);
        invulnerableUntil = Time.time + Mathf.Max(0f, respawnInvulnerability);
        environmentalProtectionUntil = invulnerableUntil;
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.RefreshPuzzleInput();
        RefreshHealth();
    }

    public void RestoreAtVine()
    {
        if (CurrentHealth <= 0 || CurrentHealth >= maximumHealth) return;
        CurrentHealth = maximumHealth;
        RefreshHealth();
    }

    private void RefreshHealth()
    {
        float ratio = CurrentHealth / (float)Mathf.Max(1, maximumHealth);
        if (healthFill != null) healthFill.fillAmount = ratio;
        if (healthPercentText != null) healthPercentText.text = Mathf.RoundToInt(ratio * 100f) + "%";
        onHealthChanged?.Invoke(CurrentHealth);
    }

    private void EndAttack()
    {
        if (!IsAttacking) return;
        if (playerAnimator != null && playerAnimator.runtimeAnimatorController == expectedController && layer >= 0)
            playerAnimator.SetLayerWeight(layer, 0f);
        IsAttacking = false;
        if (activeAttacker == this) activeAttacker = null;
        nextAttackAt = Time.time + Mathf.Max(0f, attackCooldown);
        JourneyMovementSettings.RefreshPuzzleInput();
    }
    private void Fail(string message) { Debug.LogError("JourneyPlayerCombat: " + message, this); enabled = false; }
    private void OnDisable()
    {
        if (reviveRoutine != null) { StopCoroutine(reviveRoutine); reviveRoutine = null; }
        FinishRevival();
        RestoreStoneButtons();
        if (attackButton != null) { attackButton.onClick.RemoveListener(TryAttack); attackButton.interactable = false; }
        if (defendButton != null) { defendButton.onClick.RemoveListener(TryDefend); defendButton.interactable = false; }
        EndDefense();
        EndAttack();
    }
    private void OnApplicationFocus(bool value) { focused = value; if (!value) { EndDefense(); EndAttack(); } }
    private void OnApplicationPause(bool value) { paused = value; if (value) { EndDefense(); EndAttack(); } }
}
