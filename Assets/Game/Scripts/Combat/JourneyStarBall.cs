using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[DisallowMultipleComponent, DefaultExecutionOrder(1100)]
public sealed class JourneyStarBall : MonoBehaviour
{
    private const float Release = .19f, Recovery = .48f;
    private JourneyPlayerCombat combat;
    private JourneyEquipmentInventory equipment;
    private JourneyRadialMenu radial;
    private Button fire;
    private JourneyAimInput input;
    private JourneySkeletonEnemy preview;
    private bool precise;
    private float scanAt;
    internal int Restock(int count)
    {
        if (!counter || count<=0) return 0;
        int old=ammo;
        ammo += Mathf.Clamp(count,0,Mathf.Max(0,combat.startingStarBalls-ammo));
        counter.text=ammo.ToString();
        return ammo-old;
    }
    private TMP_Text counter, feedback;
    private GameObject pool, held;
    private Material surface, ribbon;
    private Animator bound;
    private Transform upper, elbow, hand;
    private Camera view;
    private int ammo, equippedFrame, pointer = -1;
    private Vector2 press;
    private float pressTime, started, feedbackAt, equippedFrameTime;
    private bool released, attackWasActive;
    private Vector3 aim, impact;
    private JourneySkeletonEnemy target;
    private readonly List<RaycastResult> ui = new List<RaycastResult>();
    private readonly RaycastHit[] rays = new RaycastHit[64];
    private readonly List<JourneyBallFlight> flights = new List<JourneyBallFlight>();
    public bool Equipped { get; private set; }
    public bool Throwing { get; private set; }
    internal bool DraggingAim => input && input.Manual;

    internal void Initialize(JourneyPlayerCombat source, int count)
    {
        combat = source;
        radial = FindFirstObjectByType<JourneyRadialMenu>(FindObjectsInactive.Include);
        equipment = GetComponent<JourneyEquipmentInventory>();
        var icon = Resources.Load<Sprite>("JourneyStarButton");
        var shader = Resources.Load<Shader>("JourneyStarBall");
        if (!radial || !shader || !icon)
        {
            Debug.LogWarning("Star Ball requires the radial menu, shader and button sprite.", this);
            enabled = false;
            return;
        }
        ammo = count;
        surface = new Material(shader);
        ribbon = new Material(shader);
        ribbon.SetFloat("_Fx", 1f);
        pool = new GameObject("Star Ball Effects");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, gameObject.scene);
        held = JourneyBallFlight.Sphere(surface, pool.transform, JourneyBallFlight.Radius * 2f);
        held.SetActive(false);
        CreateButton(icon);
        radial.SetRuntimeItem(this, "Star Ball", icon, true, Toggle);
        radial.onSelection.AddListener(OnRadialChoice);
        combat.onRespawn.AddListener(Holster);
    }

    internal static TMP_Text Label(Transform parent, string label, Vector2 size)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<TextMeshProUGUI>();
        text.rectTransform.sizeDelta = size;
        text.raycastTarget = false;
        text.fontStyle = FontStyles.Bold;
        text.fontSize = 34;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.outlineColor = new Color32(27, 24, 58, 255);
        text.outlineWidth = .26f;
        return text;
    }

    private void CreateButton(Sprite icon)
    {
        var original = combat.attackButton;
        var src = (RectTransform)original.transform;
        var go = new GameObject("Throw Star Ball", typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = original.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(src.parent, false);
        rect.anchorMin = src.anchorMin;
        rect.anchorMax = src.anchorMax;
        rect.pivot = src.pivot;
        rect.sizeDelta = src.sizeDelta;
        rect.anchoredPosition = src.anchoredPosition;
        rect.localScale = src.localScale;
        var image = go.GetComponent<Image>();
        image.sprite = icon;
        image.preserveAspect = true;
        fire = go.GetComponent<Button>();
        fire.targetGraphic = image;
        fire.colors = original.colors;
        input=go.AddComponent<JourneyAimInput>();
        input.owner=this;
        counter = Label(rect, "Balls left", new Vector2(108, 48));
        counter.rectTransform.anchoredPosition = new Vector2(0, -src.rect.height * .38f);
        counter.text = ammo.ToString();
        feedback = Label(original.GetComponentInParent<Canvas>().rootCanvas.transform, "Ball hits", new Vector2(175, 55));
        feedback.gameObject.SetActive(false);
        go.SetActive(false);
    }

    private bool UsingStone => combat.stoneController && combat.stoneController.IsUsingStone;
    private bool CanThrow => Equipped && ammo > 0 && !Throwing && combat.GameplayActive &&
        !combat.IsAttacking && !combat.IsDefending && !UsingStone && !JourneyRideSession.IsOccupied &&
        JourneyReef.RangedAllowed(gameObject.scene) && !JourneyVoiceBoard.IsPointerCaptured &&
        !LightBrushPuzzle.IsMovementBlocked && !JourneyChestQuiz.IsBusy && combat.player.Player.IsControllable;

    private void OnRadialChoice(int index)
    {
        if (!Equipped || !equipment || index < 0 || index >= radial.items.Count) return;
        var item = equipment.Find(radial.items[index].equipmentId);
        if (item != null && item.category == JourneyEquipmentInventory.Category.Sword) Holster();
    }

    private void Toggle()
    {
        if (Equipped) { Holster(); return; }
        if (ammo <= 0)
        {
            feedback.text = "0 / " + combat.startingStarBalls;
            view = Camera.main;
            impact = combat.HitPoint;
            feedbackAt = Time.time;
            feedback.color = new Color(1f, .65f, .12f);
            feedback.gameObject.SetActive(true);
            return;
        }
        if (UsingStone || !JourneyReef.RangedAllowed(gameObject.scene) || !combat.GameplayActive) return;
        equippedFrame = Time.frameCount;
        equippedFrameTime = Time.time;
        Equipped = true;
        attackWasActive = combat.attackButton.gameObject.activeSelf;
        combat.attackButton.gameObject.SetActive(false);
        if (equipment) equipment.SetHoldingBall(true);
        fire.gameObject.SetActive(true);
    }

    internal void Holster()
    {
        if (!Equipped) return;
        Equipped = Throwing = false;
        preview=null;
        if(combat && combat.Hud) combat.Hud.Aim(null,false,Vector2.zero,false);
        pointer = -1;
        if (held) held.SetActive(false);
        if (fire) fire.gameObject.SetActive(false);
        if (combat && combat.attackButton) combat.attackButton.gameObject.SetActive(attackWasActive);
        if (equipment) equipment.SetHoldingBall(false);
    }

    private bool Blocked(Vector2 point)
    {
        if (!EventSystem.current) return false;
        ui.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, ui);
        foreach (var hit in ui)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            var go = hit.gameObject;
            if (go.GetComponentInParent<RightScreenDragArea>()) continue;
            if (go.GetComponentInParent<Selectable>() || go.GetComponentInParent<JourneyRadialMenu>() ||
                ExecuteEvents.GetEventHandler<IPointerDownHandler>(go) || ExecuteEvents.GetEventHandler<IDragHandler>(go))
                return true;
        }
        return false;
    }

    private void ReadTap()
    {
        bool touched = false;
        bool tracked = false;
        if (Touchscreen.current != null)
        {
            foreach (var touch in Touchscreen.current.touches)
            {
                var phase = touch.phase.ReadValue();
                bool ended = phase == UnityEngine.InputSystem.TouchPhase.Ended;
                bool canceled = phase == UnityEngine.InputSystem.TouchPhase.Canceled;
                if (!touch.press.isPressed && !ended && !canceled) continue;
                touched = true;
                int id = touch.touchId.ReadValue();
                Track(id, touch.position.ReadValue(), touch.press.wasPressedThisFrame, ended, canceled);
                tracked |= pointer == id;
            }
        }
        var mouse = Mouse.current;
        if (!touched && mouse != null)
        {
            Track(-2, mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame,
                mouse.leftButton.wasReleasedThisFrame, false);
            tracked = pointer == -2 && mouse.leftButton.isPressed;
        }
        if (!tracked) pointer = -1;
    }

    private void Track(int id, Vector2 point, bool down, bool up, bool cancel)
    {
        if (down && pointer == -1 && !input.Held && !Blocked(point))
        {
            pointer = id;
            press = point;
            pressTime = Time.unscaledTime;
        }
        if (id != pointer) return;
        if (cancel || Time.unscaledTime - pressTime > .36f ||
            Vector2.Distance(point, press) > Mathf.Max(12f, Screen.height * .024f)) { pointer = -1; return; }
        if (!up) return;
        pointer = -1;
        if (CanThrow && !Blocked(point)) Aim(point, false);
    }

    internal void ReleaseAim(Vector2 point, bool assist)
    {
        if (CanThrow) Aim(assist ? new Vector2(Screen.width*.5f,Screen.height*.5f) : point,assist);
    }

    private bool Visible(JourneySkeletonEnemy enemy)
    {
        return enemy && enemy.isActiveAndEnabled && !enemy.IsDead &&
            combat.HasClearLine(combat.HitPoint,enemy.HitPoint,enemy.transform) &&
            combat.HasClearLine(view.transform.position,enemy.HitPoint,enemy.transform);
    }

    private JourneySkeletonEnemy Pick(Vector2 point,bool assist,out float nearest,out bool reserved)
    {
        reserved=false;
        Ray ray=view.ScreenPointToRay(point);
        nearest=65f;
        int n=Physics.RaycastNonAlloc(ray,rays,nearest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        Collider touched=null;
        for(int i=0;i<n;i++)
        {
            var hit=rays[i];
            if (hit.distance>=nearest || hit.collider.transform.IsChildOf(transform)) continue;
            nearest=hit.distance;
            touched=hit.collider;
        }
        if (JourneyReef.Trace(gameObject.scene, ray, ref nearest, 0f) != null) return null;
        if (touched)
        {
            reserved=!assist && (touched.GetComponentInParent<JourneyChestQuiz>() ||
                touched.GetComponentInParent<JourneyQuranReader>() || touched.GetComponentInParent<JourneyVoiceBoard>() ||
                touched.GetComponentInParent<JourneyThrowableStone>());
            if (reserved) return null;
            var direct=touched.GetComponentInParent<JourneySkeletonEnemy>();
            if (direct && (!assist || Vector3.Distance(combat.HitPoint,direct.HitPoint)<=35) && Visible(direct)) return direct;
        }
        if (!assist) return null;
        float best=float.MaxValue;
        JourneySkeletonEnemy pick=null;
        foreach(var enemy in JourneySkeletonEnemy.ActiveEnemies)
        {
            if(!enemy || enemy.IsDead) continue;
            Vector3 v=view.WorldToViewportPoint(enemy.HitPoint);
            if(v.z<=0 || v.x<0 || v.x>1 || v.y<0 || v.y>1) continue;
            float distance=Vector3.Distance(combat.HitPoint,enemy.HitPoint);
            float rank=Vector2.Distance(new Vector2(v.x,v.y),Vector2.one*.5f)+distance*.009f;
            if(enemy==preview) rank-=.065f;
            if(distance>35 || rank>=best || !Visible(enemy)) continue;
            best=rank;
            pick=enemy;
        }
        return pick;
    }

    private void Aim(Vector2 point,bool assist)
    {
        view=Camera.main;
        if(!view) return;
        Ray ray=view.ScreenPointToRay(point);
        target=Pick(point,assist,out float nearest,out bool reserved);
        if(reserved) return;
        // A deliberate centre hit earns a bonus only if the projectile reaches that same enemy.
        precise=false;
        if(!assist && target)
        {
            Vector3 center=view.WorldToScreenPoint(target.HitPoint);
            float tolerance=Vector2.Distance(center,view.WorldToScreenPoint(target.HitPoint+view.transform.right*.24f));
            precise=Vector2.Distance(point,center)<=Mathf.Clamp(tolerance,Screen.height*.009f,Screen.height*.034f);
        }
        preview=target;
        aim = target ? target.HitPoint : ray.GetPoint(nearest);
        started = Time.time;
        Throwing = true;
        released = false;
        pointer = -1;
    }

    private void Update()
    {
        if (!pool) return;
        if (combat.WorldGameplayActive)
            foreach (var flight in flights) flight.Tick(Time.deltaTime);
        if (!Equipped) return;
        if (!combat.isActiveAndEnabled || !combat.WorldGameplayActive || UsingStone ||
            !JourneyReef.RangedAllowed(gameObject.scene) || JourneyRideSession.IsOccupied || combat.player.IsDead)
        { Holster(); return; }
        fire.interactable = CanThrow;
        if (!CanThrow) input.Cancel();
        if (CanThrow && !input.Held && Time.frameCount > equippedFrame)
        {
            if (JourneyPlatformControls.KeyPressed(Key.R) || JourneyPlatformControls.FirePressed)
                ReleaseAim(JourneyPlatformControls.AimPoint, Mouse.current == null);
            else if (!JourneyPlatformControls.IsDesktop) ReadTap();
        }
        else pointer = -1;
    }

    private void LateUpdate()
    {
        if (!pool) return;
        if (feedback.gameObject.activeSelf) MoveFeedback();
        if (!Equipped) return;
        view=Camera.main;
        bool manual=input.Manual;
        bool desktop=JourneyPlatformControls.WeaponAim;
        Vector2 cursor=manual ? input.Point : desktop ? JourneyPlatformControls.AimPoint :
            new Vector2(Screen.width*.5f,Screen.height*.5f);
        if (view && CanThrow && (manual || Time.unscaledTime>=scanAt))
        {
            scanAt=Time.unscaledTime+(manual ? 0 : .10f);
            preview=Pick(cursor,!manual && !desktop,out _,out _);
        }
        if (combat.Hud) combat.Hud.Aim(CanThrow ? preview : Throwing ? target : null,manual || (desktop && !combat.SharedSight),cursor,input.Cancelled);
        var anim = combat.playerAnimator;
        if (!anim || !anim.isHuman || !anim.isActiveAndEnabled) { Holster(); return; }
        if (bound != anim)
        {
            bound = anim;
            upper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            elbow = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        }
        if (!upper || !elbow || !hand) { Holster(); return; }
        float t = Throwing ? Time.time - started : 0f;
        fire.transform.localScale = combat.attackButton.transform.localScale *
            (1f - .10f * Mathf.Sin(Mathf.Clamp01(t / .23f) * Mathf.PI));
        if (Throwing && target && !target.IsDead && !released) aim = target.HitPoint;
        if (!combat.IsDefending) PoseArm(t);
        Vector3 grip = hand.position + (hand.position - elbow.position).normalized * .09f;
        held.transform.position = grip;
        held.transform.rotation = Quaternion.Euler(12, Time.time * 65f, -14);
        if (Throwing && t >= Release && !released)
        {
            released = true;
            Launch(grip);
        }
        if (Throwing && t >= Recovery)
        {
            Throwing = false;
            equippedFrameTime = Time.time;
            if (ammo == 0) { Holster(); return; }
        }
        held.SetActive(!Throwing || !released);
        float pop = Mathf.Clamp01((Time.time - equippedFrameTime) * 7f);
        held.transform.localScale = Vector3.one * (JourneyBallFlight.Radius * 2f * Mathf.SmoothStep(0f,1f,pop));
    }


    private void PoseArm(float elapsed)
    {
        // Blend over the animator's walking pose. Only the throwing arm is affected.
        Transform body = bound.transform;
        Vector3 outward = body.right;
        Vector3 up = Vector3.up;
        Vector3 forward = body.forward;
        Vector3 upperDir = -up + .4f * outward + .22f * forward;
        Vector3 lowerDir = forward + .38f * up;
        if (Throwing)
        {
            Vector3 direction = (aim - upper.position).normalized;
            float wind = Mathf.SmoothStep(0,1,elapsed / .10f);
            float send = Mathf.SmoothStep(0,1,(elapsed - .10f) / (Release - .10f));
            float back = Mathf.SmoothStep(0,1,(elapsed - Release - .05f) / (Recovery - Release - .05f));
            float mix = wind * (1f - back);
            upperDir = Vector3.Slerp(upperDir, Vector3.Slerp(outward + .5f * up - .45f * forward, direction + .22f * outward, send), mix);
            lowerDir = Vector3.Slerp(lowerDir, Vector3.Slerp(up - .4f * forward, direction, send), mix);
        }
        upper.rotation = Quaternion.FromToRotation(elbow.position - upper.position, upperDir) * upper.rotation;
        elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, lowerDir) * elbow.rotation;
    }

    private void Launch(Vector3 grip)
    {
        JourneyBallFlight free = null;
        foreach (var flight in flights) if (!flight.Busy) { free = flight; break; }
        if (free == null) { free = new JourneyBallFlight(this, pool.transform, surface, ribbon); flights.Add(free); }
        // A close wall may sit between the shoulder and the extended hand.
        Vector3 start = combat.HitPoint;
        Vector3 reach = grip - start;
        if (reach.sqrMagnitude > .0001f)
        {
            int n = Physics.SphereCastNonAlloc(start, JourneyBallFlight.Radius, reach.normalized, rays,
                reach.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (rays[i].collider.transform.IsChildOf(transform)) continue;
                grip = start;
                break;
            }
        }
        counter.text=(--ammo).ToString();
        if(combat.Hud) combat.Hud.Throw();
        var seaLock=JourneyReef.LockOn(gameObject.scene,Camera.main,grip,aim,JourneyBallFlight.Radius);
        free.SeaLock=seaLock;
        if(seaLock!=null) free.Launch(grip,seaLock.Pos,null,false);
        else free.Launch(grip,aim,target,precise);
    }

    internal void Contact(JourneySkeletonEnemy enemy,bool bonus)
    {
        if (enemy) enemy.ReceiveBallHit(combat,bonus);
    }

    private void MoveFeedback()
    {
        float t = (Time.time - feedbackAt) / .72f;
        if (!view || t >= 1f || !combat.WorldGameplayActive) { feedback.gameObject.SetActive(false); return; }
        Vector3 point = view.WorldToScreenPoint(impact + Vector3.up * (.4f + t * .6f));
        if (point.z <= 0) { feedback.gameObject.SetActive(false); return; }
        feedback.rectTransform.position = point;
        feedback.alpha = Mathf.Clamp01((1f - t) * 3);
    }

    private void OnDisable()
    {
        Holster();
        if (pool) pool.SetActive(false);
        if (feedback) feedback.gameObject.SetActive(false);
    }
    private void OnEnable() { if (pool) pool.SetActive(true); }
    private void OnDestroy()
    {
        if (radial)
        {
            radial.onSelection.RemoveListener(OnRadialChoice);
            radial.SetRuntimeItem(this, "", null, false, null);
        }
        if (combat) combat.onRespawn.RemoveListener(Holster);
        if (fire) Destroy(fire.gameObject);
        if (feedback) Destroy(feedback.gameObject);
        if (pool) Destroy(pool);
        if (surface) Destroy(surface);
        if (ribbon) Destroy(ribbon);
    }
}
