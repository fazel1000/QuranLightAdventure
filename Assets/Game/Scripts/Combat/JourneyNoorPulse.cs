using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Fictional crystal magic for Journey of Light. Uses the existing enemy health,
// scoring, animations, radial menu, mobile input and gameplay pause contracts.
[DisallowMultipleComponent, DefaultExecutionOrder(1150)]
public sealed class JourneyNoorPulse : MonoBehaviour
{
    public const string SceneName = "First Grade of Elementary School";
    internal const string IconResource = "JourneyNoorPulseIcon";
    private const string LabelResource = "Noor Pulse";
    private const int Capacity = 6;
    private const float Cooldown = .38f, RechargeDelay = .9f, RechargeInterval = .46f;
    private JourneyPlayerCombat combat;
    private JourneyStarBall star;
    private JourneyEquipmentInventory inventory;
    private JourneyRadialMenu radial;
    private JourneyRadialMenu.Item radialItem;
    private JourneyWardrobeRoom wardrobe;
    private JourneyNoorPulseInput input;
    private Button fire;
    private TMP_Text counter;
    private readonly List<Image> cells = new List<Image>(Capacity);
    private JourneyNoorPulseVisual visual;
    private AudioSource sound;
    private AudioClip equipClip, pulseClip, contactClip, chargeClip;
    private Animator bound;
    private Transform upper, elbow, hand;
    private Camera view;
    private JourneySkeletonEnemy preview;
    private int energy = Capacity, shownEnergy = -1;
    private bool initialized, attackWasActive, focused = true, paused;
    private float nextUse, rechargeAt, nextPreview, actionAt = -10f;
    private Vector3 poseDirection;
    public bool Equipped { get; private set; }

    internal void Initialize(JourneyPlayerCombat source, JourneyStarBall ball)
    {
        if (initialized || gameObject.scene.name != SceneName) return;
        combat = source; star = ball;
        if (!combat || !combat.attackButton) { enabled = false; return; }
        inventory = GetComponent<JourneyEquipmentInventory>();
        radial = FindFirstObjectByType<JourneyRadialMenu>(FindObjectsInactive.Include);
        wardrobe = FindFirstObjectByType<JourneyWardrobeRoom>(FindObjectsInactive.Include);
        Sprite icon = Resources.Load<Sprite>(IconResource);
        Shader shader = Resources.Load<Shader>("JourneyNoorCrystal");
        Shader lineShader = Resources.Load<Shader>("JourneyNoorLightTrail");
        Canvas canvas = combat.attackButton.GetComponentInParent<Canvas>(true);
        if (!radial || radial.gameObject.scene != gameObject.scene || !icon || !shader || !lineShader || !canvas)
        {
            Debug.LogWarning("Noor Pulse: radial menu, Canvas, icon or crystal shader missing.", this);
            enabled = false; return;
        }
        visual = new JourneyNoorPulseVisual(shader, lineShader, gameObject.scene);
        equipClip = Resources.Load<AudioClip>("JourneyNoorEquip");
        pulseClip = Resources.Load<AudioClip>("JourneyNoorPulseSound");
        contactClip = Resources.Load<AudioClip>("JourneyNoorContact");
        chargeClip = Resources.Load<AudioClip>("JourneyNoorCharge");
        sound = gameObject.AddComponent<AudioSource>(); sound.playOnAwake = false;
        sound.spatialBlend = 0f; sound.loop = false;
        if (combat.effectsSource) sound.outputAudioMixerGroup = combat.effectsSource.outputAudioMixerGroup;
        BuildButton(icon);
        radial.SetRuntimeItem(this, LabelResource, icon, true, Toggle);
        radialItem = radial.items.Find(item => item != null && item.name == LabelResource && item.icon == icon && string.IsNullOrEmpty(item.equipmentId));
        radial.onSelection.AddListener(OnRadialChoice);
        combat.onRespawn.AddListener(OnRespawn);
        JourneyLocalization.Changed += Localize;
        initialized = true; Localize(); UpdateEnergyUI();
    }

    private void BuildButton(Sprite icon)
    {
        var original = combat.attackButton;
        var source = (RectTransform)original.transform;
        var go = new GameObject("Noor Pulse Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = original.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(source.parent, false); rect.anchorMin = source.anchorMin; rect.anchorMax = source.anchorMax;
        rect.pivot = source.pivot; rect.sizeDelta = source.sizeDelta;
        rect.anchoredPosition3D = source.anchoredPosition3D; rect.localRotation = source.localRotation; rect.localScale = source.localScale;
        var image = go.GetComponent<Image>(); image.sprite = icon; image.preserveAspect = true;
        fire = go.GetComponent<Button>(); fire.targetGraphic = image; fire.colors = original.colors;
        fire.navigation = new Navigation { mode = Navigation.Mode.None };
        input = go.AddComponent<JourneyNoorPulseInput>(); input.owner = this;
        counter = JourneyStarBall.Label(rect, "Noor charge", new Vector2(108f, 42f));
        counter.rectTransform.anchoredPosition = new Vector2(0f, -source.rect.height * .35f);
        counter.fontSize = 25f; counter.raycastTarget = false;
        for (int i = 0; i < Capacity; i++)
        {
            var segment = new GameObject("Light " + (i + 1), typeof(RectTransform), typeof(Image));
            segment.layer = go.layer;
            var part = (RectTransform)segment.transform; part.SetParent(rect, false);
            part.anchorMin = part.anchorMax = new Vector2(.5f, .5f);
            part.sizeDelta = new Vector2(13f, 5f);
            part.anchoredPosition = new Vector2((i - (Capacity - 1) * .5f) * 17f, -source.rect.height * .49f);
            var cell = segment.GetComponent<Image>(); cell.raycastTarget = false; cells.Add(cell);
        }
        go.SetActive(false);
    }

    private void Localize()
    {
        if (radialItem != null)
            radialItem.name = JourneyLocalization.Choose("پرتو نور", LabelResource, "نبضة النور");
        if (fire) fire.gameObject.name = "Noor Pulse Button";
    }

    private bool BusyWithStone => combat && combat.stoneController && combat.stoneController.IsUsingStone;
    private bool FootGameplay => initialized && combat && combat.isActiveAndEnabled && combat.WorldGameplayActive &&
        combat.player && !combat.player.IsDead && !JourneyRideSession.IsOccupied && !JourneyPlayerSwimming.IsSwimming &&
        !BusyWithStone && !JourneyQuranReader.WorldSuspended && (!wardrobe || !wardrobe.IsOpen);
    private bool CanAim => Equipped && FootGameplay && combat.GameplayActive && !combat.IsAttacking && !combat.IsDefending &&
        !LightBrushPuzzle.IsMovementBlocked && !JourneyVoiceBoard.IsPointerCaptured && !JourneyChestQuiz.IsBusy &&
        combat.player.Player.IsControllable && focused && !paused && hand;
    public bool CanFire => CanAim && energy > 0 && Time.time >= nextUse;

    private void Toggle()
    {
        if (Equipped) { Holster(); return; }
        if (!FootGameplay || !combat.GameplayActive || !BindHand()) return;
        // Transfer between held items before taking control of the attack slot.
        if (star && star.Equipped) star.Holster();
        attackWasActive = combat.attackButton.gameObject.activeSelf;
        combat.attackButton.gameObject.SetActive(false);
        if (inventory) inventory.SetHoldingBall(true);
        Equipped = true; actionAt = -10f; preview = null; nextPreview = 0f;
        visual.SetHeld(true); fire.gameObject.SetActive(true);
        UpdateEnergyUI(); Play(equipClip, .8f);
    }

    private void OnRadialChoice(int index)
    {
        if (!Equipped || !radial || index < 0 || index >= radial.items.Count) return;
        var chosen = radial.items[index];
        if (chosen == radialItem) return;
        // Keep compatible shield and armor selections; a different held item
        // or sword must first release the shared attack slot and right hand.
        var catalog = inventory && chosen != null ? inventory.Find(chosen.equipmentId) : null;
        if (catalog != null && catalog.category != JourneyEquipmentInventory.Category.Sword) return;
        Holster();
    }

    internal void Holster()
    {
        if (!Equipped) return;
        Equipped = false; preview = null; if (input) input.Cancel();
        if (visual != null) visual.SetHeld(false);
        if (fire) fire.gameObject.SetActive(false);
        if (combat && combat.Hud) combat.Hud.Aim(null, false, Vector2.zero, false);
        if (combat && combat.attackButton) combat.attackButton.gameObject.SetActive(attackWasActive);
        if (inventory) inventory.SetHoldingBall(false);
    }
    private void OnRespawn()
    {
        Holster(); energy = Capacity; rechargeAt = nextUse = 0f; UpdateEnergyUI();
        visual?.ClearEffect();
    }

    private bool BindHand()
    {
        var anim = combat.playerAnimator;
        if (!anim || !anim.isHuman || !anim.isActiveAndEnabled) return false;
        if (bound != anim || !hand || !upper || !elbow)
        {
            bound = anim; upper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            elbow = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        }
        return hand && elbow && upper;
    }

    private void Update()
    {
        if (!initialized) return;
        if (combat && combat.WorldGameplayActive)
        {
            if (energy < Capacity && Time.time >= rechargeAt)
            {
                energy++; rechargeAt = Time.time + RechargeInterval; UpdateEnergyUI();
                if (energy == Capacity && Equipped) Play(chargeClip, .48f);
            }
            visual.Tick(Time.deltaTime);
        }
        else visual.ClearEffect();

        if (!Equipped) return;
        if (!FootGameplay || !focused || paused || !BindHand()) { Holster(); return; }
        fire.interactable = CanFire;
        if (!CanFire && input.Held) input.Cancel();
#if UNITY_EDITOR || UNITY_STANDALONE
        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame && CanFire && !input.Held)
            ReleasePulse(new Vector2(Screen.width * .5f, Screen.height * .5f));
#endif
    }

    private void LateUpdate()
    {
        if (!Equipped || !BindHand()) return;
        view = Camera.main;
        Vector2 cursor = input ? input.Point : new Vector2(Screen.width * .5f, Screen.height * .5f);
        bool showAim = CanAim && view && fire.gameObject.activeInHierarchy;
        if (showAim && Time.unscaledTime >= nextPreview)
        {
            nextPreview = Time.unscaledTime + .07f;
            preview = GetGameTarget(cursor, out _, out _);
        }
        if (combat.Hud) combat.Hud.Aim(showAim ? preview : null, showAim, cursor, input && input.Cancelled);
        if (!combat.IsDefending && !combat.IsAttacking && showAim)
        {
            var direction = view.ScreenPointToRay(cursor).direction;
            if (Time.time - actionAt < .22f) direction = poseDirection;
            Pose(direction);
            visual.Place(hand.position + (hand.position - elbow.position).normalized * .045f,
                direction, Time.time - actionAt);
            visual.SetHeld(true);
        }
        else
        {
            Vector3 direction = (hand.position - elbow.position).normalized;
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            visual.Place(hand.position, direction, 1f);
            visual.SetHeld(!combat.IsDefending && !combat.IsAttacking && !JourneyRadialMenu.IsOpen && !JourneyQuranReader.WorldSuspended);
        }
    }

    private void Pose(Vector3 direction)
    {
        // Blend a cartoon casting pose over the existing locomotion animation.
        if (direction.sqrMagnitude < .001f) return;
        Vector3 outside = bound.transform.right;
        Vector3 arm = (direction + outside * .24f - Vector3.up * .32f).normalized;
        Vector3 forearm = (direction + Vector3.up * .12f).normalized;
        Vector3 upperCurrent = elbow.position - upper.position;
        if (upperCurrent.sqrMagnitude > .00001f)
            upper.rotation = Quaternion.Slerp(upper.rotation, Quaternion.FromToRotation(upperCurrent, arm) * upper.rotation, .83f);
        Vector3 lowerCurrent = hand.position - elbow.position;
        if (lowerCurrent.sqrMagnitude > .00001f)
            elbow.rotation = Quaternion.Slerp(elbow.rotation, Quaternion.FromToRotation(lowerCurrent, forearm) * elbow.rotation, .90f);
    }

    private readonly RaycastHit[] gameHits = new RaycastHit[64];
    private JourneySkeletonEnemy GetGameTarget(Vector2 cursor, out Vector3 end, out bool obstruction)
    {
        end = transform.position; obstruction = false;
        if (!view) return null;
        const float reach = 40f; // Unity scene units only.
        Ray ray = view.ScreenPointToRay(cursor);
        end = ray.GetPoint(reach);
        int hitCount = Physics.RaycastNonAlloc(ray, gameHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Collider closest = null; float distance = reach;
        for (int i = 0; i < hitCount; i++)
        {
            var hit = gameHits[i];
            if (!hit.collider || hit.collider.transform.IsChildOf(combat.PlayerTransform) || hit.distance >= distance) continue;
            closest = hit.collider; distance = hit.distance; end = hit.point;
        }
        if (hitCount == gameHits.Length) { obstruction = true; return null; }
        if (closest)
        {
            obstruction = true;
            var enemy = closest.GetComponentInParent<JourneySkeletonEnemy>();
            if (Eligible(enemy)) { end = enemy.HitPoint; return enemy; }
        }
        // Mild assist only for visible fictional game enemies directly beside
        // the cursor; never bypass scene geometry or select scenery/puzzle objects.
        float best = Mathf.Max(16f, Screen.height * .045f); JourneySkeletonEnemy selected = null;
        foreach (var enemy in JourneySkeletonEnemy.ActiveEnemies)
        {
            if (!enemy || enemy.IsDead) continue;
            var sp = view.WorldToScreenPoint(enemy.HitPoint);
            if (sp.z <= 0f || sp.x < 0 || sp.x > Screen.width || sp.y < 0 || sp.y > Screen.height) continue;
            float offset = Vector2.Distance(cursor, new Vector2(sp.x, sp.y));
            if (offset >= best || !Eligible(enemy)) continue;
            best = offset; selected = enemy;
        }
        if (selected) { end = selected.HitPoint; obstruction = true; }
        return selected;
    }

    private bool Eligible(JourneySkeletonEnemy enemy)
    {
        if (!enemy || enemy.IsDead || !enemy.isActiveAndEnabled || enemy.gameObject.scene != gameObject.scene ||
            enemy.playerCombat != combat || Vector3.Distance(combat.HitPoint, enemy.HitPoint) > 40f) return false;
        return combat.HasClearLine(view.transform.position, enemy.HitPoint, enemy.transform) &&
            combat.HasClearLine(combat.HitPoint, enemy.HitPoint, enemy.transform);
    }

    internal void ReleasePulse(Vector2 point)
    {
        if (!CanFire || !BindHand()) return;
        view = Camera.main;
        if (!view) return;
        JourneySkeletonEnemy enemy = GetGameTarget(point, out Vector3 end, out bool contact);
        Vector3 start = hand.position;
        if (enemy && !combat.HasClearLine(start, enemy.HitPoint, enemy.transform))
        { enemy = null; contact = false; end = Vector3.Lerp(combat.HitPoint, start, .3f); }
        poseDirection = (end - start).normalized;
        if (poseDirection.sqrMagnitude < .001f) poseDirection = view.transform.forward;
        if (!combat.HasClearLine(combat.HitPoint, start, combat.PlayerTransform))
        { start = combat.HitPoint; end = start + poseDirection * .18f; enemy = null; contact = false; }
        energy--; nextUse = Time.time + Cooldown; rechargeAt = Time.time + RechargeDelay; actionAt = Time.time;
        UpdateEnergyUI(); Play(pulseClip, 1f);
        bool hit = enemy && enemy.ReceiveBallHit(combat, false);
        if (hit) { preview = enemy; Play(contactClip, .48f); }
        visual.Pulse(start, end, hit || contact);
    }

    private void UpdateEnergyUI()
    {
        if (!counter || energy == shownEnergy) return;
        shownEnergy = energy; counter.text = energy + "/" + Capacity;
        counter.color = energy == 0 ? new Color(1f, .54f, .25f) : Color.white;
        for (int i = 0; i < cells.Count; i++)
            cells[i].color = i < energy ? new Color(.26f, 1f, .90f, 1f) : new Color(.24f, .15f, .22f, .90f);
    }
    private void Play(AudioClip clip, float gain)
    {
        if (clip && sound && combat && combat.combatVolume > 0) sound.PlayOneShot(clip, Mathf.Clamp01(combat.combatVolume * gain));
    }
    private void OnApplicationFocus(bool value) { focused = value; if (!value) Holster(); }
    private void OnApplicationPause(bool value) { paused = value; if (value) Holster(); }
    private void OnDisable() { Holster(); visual?.ClearEffect(); }
    private void OnDestroy()
    {
        Holster(); JourneyLocalization.Changed -= Localize;
        if (radial) { radial.onSelection.RemoveListener(OnRadialChoice); radial.SetRuntimeItem(this, "", null, false, null); }
        if (combat) combat.onRespawn.RemoveListener(OnRespawn);
        if (fire) Destroy(fire.gameObject);
        if (sound) Destroy(sound);
        visual?.Dispose();
    }
}
