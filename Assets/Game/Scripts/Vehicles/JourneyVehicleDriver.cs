using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Cameras;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(1500), DisallowMultipleComponent]
public sealed class JourneyVehicleDriver : MonoBehaviour
{
    public Character player;
    public JourneyMenuController menu;
    public Camera viewCamera;
    public TCamera gameCreatorCamera;
    public GameObject drivingPanel;
    public Button enterButton, exitButton;
    public JourneyVehiclePedal gas, brake, nitro;
    public GameObject[] onFootUI;
    public Behaviour[] suspendWhileDriving;
    [Min(1f)] public float enterDistance = 3f;
    [Min(0.1f)] public float exitMaximumSpeed = 2f;
    public LayerMask environmentMask = ~0;
    [Min(0.1f)] public float exitCapsuleRadius = 0.3f;
    [Min(1f)] public float exitCapsuleHeight = 1.8f;
    public bool IsDriving => current != null;
    private JourneyVehicle current, nearest;
    private bool characterEnabled, cameraEnabled, focus = true, paused;
    private Vector3 entryPosition;
    private Quaternion entryRotation;
    private readonly Dictionary<Behaviour, bool> behaviours = new Dictionary<Behaviour, bool>();
    private readonly Dictionary<Renderer, bool> renderers = new Dictionary<Renderer, bool>();
    private readonly Dictionary<Collider, bool> colliders = new Dictionary<Collider, bool>();
    private readonly Dictionary<GameObject, bool> ui = new Dictionary<GameObject, bool>();
    private readonly RaycastHit[] hits = new RaycastHit[64];
    private readonly Collider[] overlaps = new Collider[64];
    private bool activeSession;
    private bool Gameplay => focus && !paused && Time.timeScale > 0f && menu != null && menu.IsGameplayActive;
    private void OnEnable()
    {
        if (enterButton != null) enterButton.onClick.AddListener(Enter);
        if (exitButton != null) exitButton.onClick.AddListener(Exit);
    }
    private void Update()
    {
        if (activeSession && (current == null || !current.isActiveAndEnabled)) Leave(entryPosition - Vector3.up * (player != null ? player.Motion.Height * 0.5f : 0f), entryRotation);
        nearest = null;
        if (!activeSession && Gameplay && player != null && !JourneyRideSession.BusyFor(this) && !JourneyRadialMenu.IsOpen &&
            !JourneyStoneThrowController.IsMovementBlocked && !LightBrushPuzzle.IsMovementBlocked)
        {
            float distance = enterDistance * enterDistance;
            foreach (JourneyVehicle car in JourneyVehicle.Available)
            {
                if (car == null || !car.Ready || car.IsOccupied || car.IsInWater || car.IsTilted || car.SpeedKph > exitMaximumSpeed) continue;
                float next = (car.driverSeat.position - player.transform.position).sqrMagnitude;
                if (next < distance) { distance = next; nearest = car; }
            }
        }
        bool touch = !JourneyPlatformControls.IsDesktop;
        if (enterButton != null) enterButton.gameObject.SetActive(touch && !activeSession && Gameplay && nearest != null);
        if (exitButton != null && exitButton.gameObject.activeSelf != (touch && activeSession && Gameplay))
            exitButton.gameObject.SetActive(touch && activeSession && Gameplay);
        if (drivingPanel != null) drivingPanel.SetActive(activeSession && Gameplay);
        if (!activeSession || current == null) return;
        current.Freeze(!Gameplay);
        if (!Gameplay) { ResetInput(); return; }
        if (exitButton != null) exitButton.interactable = current.CanExit(exitMaximumSpeed);
        bool desktop = JourneyPlatformControls.IsDesktop;
        var keys = desktop ? UnityEngine.InputSystem.Keyboard.current : null;
        bool keyboardGas = keys != null && JourneyPlatformControls.CanNavigate && (JourneyPlatformControls.KeyHeld(UnityEngine.InputSystem.Key.W) || keys.upArrowKey.isPressed);
        bool keyboardBrake = keys != null && JourneyPlatformControls.CanNavigate && (JourneyPlatformControls.KeyHeld(UnityEngine.InputSystem.Key.S) || keys.downArrowKey.isPressed);
        current.SetInput(JourneyMovementSettings.ReadDrivingSteering(), keyboardGas || (gas != null && gas.Held) ? 1f : 0f,
            keyboardBrake || (brake != null && brake.Held) ? 1f : 0f, false);
        bool pedalBoost = nitro != null && nitro.ConsumePress();
        if (pedalBoost || JourneyPlatformControls.KeyPressed(UnityEngine.InputSystem.Key.LeftShift)) current.RequestNitro();
    }
    internal bool TryDesktopEnter()
    {
        if (!isActiveAndEnabled || !JourneyPlatformControls.IsDesktop || !nearest || activeSession ||
            !nearest.Ready || nearest.IsOccupied || nearest.IsInWater || nearest.IsTilted ||
            nearest.SpeedKph > exitMaximumSpeed || !player ||
            (nearest.driverSeat.position-player.transform.position).sqrMagnitude > enterDistance*enterDistance)
            return false;
        Enter();
        return activeSession;
    }
    public void Enter()
    {
        if (activeSession || !Gameplay || nearest == null || player == null || JourneyRadialMenu.IsOpen || JourneyRideSession.BusyFor(this)) return;
        if (!JourneyMovementSettings.HasSharedJoystick)
        { Debug.LogWarning("Select Player > Input Move > Mobile > Left Stick Or Drag before driving.", this); return; }
        if (!JourneyRideSession.TryAcquire(this, nearest.driverSeat)) return;
        current = nearest;
        entryPosition = player.transform.position;
        entryRotation = player.transform.rotation;
        characterEnabled = player.enabled;
        cameraEnabled = gameCreatorCamera != null && gameCreatorCamera.enabled;
        behaviours.Clear(); renderers.Clear(); colliders.Clear(); ui.Clear();
        if (suspendWhileDriving != null) foreach (Behaviour item in suspendWhileDriving)
        {
            if (item == null || item == this || item == player || item == menu || item is JourneyMovementSettings) continue;
            if (!behaviours.ContainsKey(item)) { behaviours.Add(item, item.enabled); item.enabled = false; }
        }
        foreach (Renderer item in player.GetComponentsInChildren<Renderer>(true))
        { renderers.Add(item, item.enabled); item.enabled = false; }
        foreach (Collider item in player.GetComponentsInChildren<Collider>(true))
        { colliders.Add(item, item.enabled); item.enabled = false; }
        if (onFootUI != null) foreach (GameObject item in onFootUI)
            if (item != null && !ui.ContainsKey(item)) { ui.Add(item, item.activeSelf); item.SetActive(false); }
        player.enabled = false;
        if (gameCreatorCamera != null) gameCreatorCamera.enabled = false;
        activeSession = true;
        current.SetOccupied(true);
        ResetInput();
        JourneyMovementSettings.SetDrivingMode(true);
        FollowCamera(true);
    }
    public void Exit()
    {
        if (!activeSession || current == null || !Gameplay || !current.CanExit(exitMaximumSpeed)) return;
        if (!TryExit(out Vector3 position))
        { Debug.LogWarning("Exit blocked: there is no clear ground or water beside the vehicle.", current); return; }
        Vector3 forward = Vector3.ProjectOnPlane(current.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(current.transform.up, Vector3.up);
        Quaternion rotation = forward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(forward, Vector3.up) : entryRotation;
        Leave(position, rotation);
    }
    // All candidate positions represent the feet. Never use the tilted car's
    // local up vector: an overturned ExitPoint can be underground or inside the hull.
    private bool TryExit(out Vector3 position)
    {
        float height = Mathf.Max(exitCapsuleHeight, player.Motion.Height);
        float radius = Mathf.Min(exitCapsuleRadius, height * 0.49f);
        Bounds hull = current.bodyCollider.bounds;
        Vector3 authored = current.exitPoint.position;
        JourneyWaterVolume volume = current.CurrentWater;
        if (volume != null && TryWaterExit(authored, volume, hull, height, radius, out position)) return true;
        if (volume == null && TryGroundExit(authored, height, radius, out position)) return true;

        // Test the authored side first, then all sides, a little farther out if
        // necessary. The body stays wherever physics left it.
        Vector3 side = Vector3.ProjectOnPlane(authored - hull.center, Vector3.up).normalized;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        for (int ring = 0; ring < 3; ring++)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 direction = Quaternion.Euler(0f, i * 45f, 0f) * side;
                float extent = Mathf.Abs(direction.x) * hull.extents.x + Mathf.Abs(direction.z) * hull.extents.z;
                Vector3 candidate = hull.center + direction * (extent + radius + 0.35f + ring * 0.8f);
                if (volume != null && TryWaterExit(candidate, volume, hull, height, radius, out position)) return true;
                if (TryGroundExit(candidate, height, radius, out position)) return true;
            }
        }
        position = default;
        return false;
    }

    private bool TryGroundExit(Vector3 candidate, float height, float radius, out Vector3 feet)
    {
        feet = default;
        float startY = Mathf.Max(candidate.y, current.bodyCollider.bounds.max.y) + 1.25f;
        Vector3 start = new Vector3(candidate.x, startY, candidate.z);
        int count = Physics.RaycastNonAlloc(start, Vector3.down, hits, 6f, environmentMask, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return false;
        float distance = float.PositiveInfinity;
        RaycastHit floor = default;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].transform.IsChildOf(current.transform) || hits[i].transform.IsChildOf(player.transform)) continue;
            if (hits[i].distance < distance) { distance = hits[i].distance; floor = hits[i]; }
        }
        if (float.IsPositiveInfinity(distance) || floor.normal.y < 0.65f) return false;
        feet = floor.point + Vector3.up * 0.06f;
        // Don't choose a submerged floor as a walking exit.
        JourneyWaterVolume water = JourneyWaterVolume.FindAt(feet, gameObject.scene);
        if (water != null && water.ContainsWaterAt(feet + Vector3.up * (height * 0.75f))) return false;
        return IsExitClear(feet, height, radius);
    }

    private bool TryWaterExit(Vector3 candidate, JourneyWaterVolume water, Bounds hull,
        float height, float radius, out Vector3 feet)
    {
        feet = default;
        if (!water.IsUsable || !water.ContainsHorizontal(candidate, radius + 0.1f)) return false;
        float minY = water.Region.bounds.min.y + 0.1f;
        float maxY = water.SurfaceY - height - 0.15f;
        if (maxY < minY || hull.max.y < minY - 1f) return false;
        // Place the complete capsule underwater beside the car so the existing
        // swimming controller can engage immediately on the next gameplay frame.
        float baseY = Mathf.Clamp(hull.center.y - height * 0.5f, minY, maxY);
        for (int i = 0; i < 5; i++)
        {
            feet = new Vector3(candidate.x, Mathf.Min(maxY, baseY + i * 0.6f), candidate.z);
            if (water.ContainsWaterAt(feet) && water.ContainsWaterAt(feet + Vector3.up * height) &&
                IsExitClear(feet, height, radius)) return true;
        }
        return false;
    }

    private bool IsExitClear(Vector3 feet, float height, float radius)
    {
        int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * radius,
            feet + Vector3.up * (height - radius), radius, overlaps, environmentMask, QueryTriggerInteraction.Ignore);
        if (count == overlaps.Length) return false;
        for (int i = 0; i < count; i++)
            if (!overlaps[i].transform.IsChildOf(player.transform)) return false;

        // Block egress through walls, but ignore the car itself and the hidden player.
        Vector3 target = feet + Vector3.up * (height * 0.5f);
        Vector3 origin = current.bodyCollider.bounds.center;
        Vector3 movement = target - origin;
        if (movement.sqrMagnitude < 0.001f) return false;
        count = Physics.RaycastNonAlloc(origin, movement.normalized, hits, movement.magnitude,
            environmentMask, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return false;
        for (int i = 0; i < count; i++)
            if (!hits[i].transform.IsChildOf(current.transform) && !hits[i].transform.IsChildOf(player.transform))
                return false;
        return true;
    }
    private void Leave(Vector3 position, Quaternion rotation)
    {
        if (!activeSession) return;
        ResetInput();
        if (current != null) { current.Freeze(false); current.SetOccupied(false); }
        current = null; activeSession = false; JourneyRideSession.Release(this);
        JourneyMovementSettings.SetDrivingMode(false);
        if (player != null)
        {
            player.Driver.SetPosition(position);
            player.Driver.SetRotation(rotation);
            player.Driver.ResetVerticalVelocity();
            player.enabled = characterEnabled;
        }
        foreach (var pair in colliders) if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in renderers) if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in behaviours) if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in ui) if (pair.Key != null) pair.Key.SetActive(pair.Value);
        if (gameCreatorCamera != null)
        {
            gameCreatorCamera.enabled = cameraEnabled;
            if (cameraEnabled)
            {
                if (gameCreatorCamera.Transition.CurrentShotCamera != null)
                    gameCreatorCamera.Transition.CurrentShotCamera.OnEnableShot(gameCreatorCamera);
                gameCreatorCamera.Sync();
            }
        }
        if (drivingPanel != null) drivingPanel.SetActive(false);
    }
    private void LateUpdate()
    {
        if (!activeSession || current == null || player == null) return;
        player.transform.SetPositionAndRotation(current.driverSeat.position, current.driverSeat.rotation);
        if (Gameplay) FollowCamera(false);
    }
    private Vector2 desktopOrbit;
    private void FollowCamera(bool snap)
    {
        if (viewCamera == null || current == null) return;
        Vector3 target = current.cameraTarget.position;
        Vector3 forward = Vector3.ProjectOnPlane(current.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f) forward = Vector3.forward;
        Vector3 desired = target - forward * current.cameraDistance + Vector3.up * current.cameraHeight;
        Vector3 direction = desired - target;
        direction = JourneyPlatformControls.Orbit(direction, ref desktopOrbit, snap);
        float length = direction.magnitude;
        int count = Physics.SphereCastNonAlloc(target, 0.2f, direction.normalized, hits, length, environmentMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!hits[i].transform.IsChildOf(current.transform) && !hits[i].transform.IsChildOf(player.transform))
                length = Mathf.Min(length, Mathf.Max(0.3f, hits[i].distance - 0.1f));
        desired = target + direction.normalized * length;
        viewCamera.transform.position = snap ? desired : Vector3.Lerp(viewCamera.transform.position, desired, 1f - Mathf.Exp(-8f * Time.deltaTime));
        Vector3 look = target - viewCamera.transform.position;
        if (look.sqrMagnitude > 0.001f) viewCamera.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
    }
    private void ResetInput()
    {
        if (gas != null) gas.ResetInput(); if (brake != null) brake.ResetInput(); if (nitro != null) nitro.ResetInput();
        if (current != null) current.SetInput(0f, 0f, 1f, false);
    }
    private void OnApplicationFocus(bool value) { focus = value; if (!value) ResetInput(); }
    private void OnApplicationPause(bool value) { paused = value; if (value) ResetInput(); }
    private void OnDisable()
    {
        if (enterButton != null) enterButton.onClick.RemoveListener(Enter);
        if (exitButton != null) exitButton.onClick.RemoveListener(Exit);
        if (activeSession) Leave(entryPosition - Vector3.up * (player != null ? player.Motion.Height * 0.5f : 0f), entryRotation);
        if (enterButton != null) enterButton.gameObject.SetActive(false);
    }
}
