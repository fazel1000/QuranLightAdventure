using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One reader per scene for an arbitrary number of collectibles. The tap is
// checked on both press and release, so a camera swipe never takes a reward.
[DefaultExecutionOrder(1100)]
public sealed class JourneySeaTreasureInput : MonoBehaviour
{
    private JourneyPlayerSwimming swimmer;
    private JourneyMenuController menu;
    private readonly Dictionary<int, Press> touches = new Dictionary<int, Press>();
    private Press mouse;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private struct Press { public JourneySeaTreasure target; public Vector2 position; }
    private Camera View => swimmer && swimmer.viewCamera && swimmer.viewCamera.isActiveAndEnabled
        ? swimmer.viewCamera : Camera.main;

    internal static void Ensure(Scene scene)
    {
        foreach (var existing in FindObjectsByType<JourneySeaTreasureInput>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (existing.gameObject.scene == scene) return;
        var go = new GameObject("Sea Treasure Input");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<JourneySeaTreasureInput>();
    }

    private bool CanRead()
    {
        if (!menu || !swimmer)
        {
            foreach (var m in FindObjectsByType<JourneyMenuController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.gameObject.scene == gameObject.scene) { menu = m; break; }
            foreach (var s in FindObjectsByType<JourneyPlayerSwimming>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.gameObject.scene == gameObject.scene && s.player && s.player.IsPlayer) { swimmer = s; break; }
        }
        return menu && menu.IsGameplayActive && Time.timeScale > 0f && swimmer &&
            swimmer.player && !swimmer.player.IsDead &&
            !JourneyRideSession.IsOccupied && !JourneyRadialMenu.IsOpen && !JourneyQuranReader.IsOpen &&
            !LightBrushPuzzle.IsMovementBlocked && View;
    }

    private void Update()
    {
        if (!CanRead()) { touches.Clear(); mouse = default; return; }
        bool anyTouch = false;
        if (Touchscreen.current != null)
        {
            var controls = Touchscreen.current.touches;
            for (int i = 0; i < controls.Count; i++)
            {
                var contact = controls[i];
                var position = contact.position.ReadValue();
                if (contact.press.isPressed || contact.press.wasReleasedThisFrame) anyTouch = true;
                if (contact.press.wasPressedThisFrame) touches[i] = Record(position);
                if (contact.press.wasReleasedThisFrame)
                {
                    if (touches.TryGetValue(i, out var from)) Release(from, position);
                    touches.Remove(i);
                }
                else if (!contact.press.isPressed) touches.Remove(i);
                else if (touches.TryGetValue(i, out var active) && Moved(active, position)) touches.Remove(i);
            }
        }
        if (anyTouch || Mouse.current == null) { mouse = default; return; }
        var point = Mouse.current.position.ReadValue();
        if (Mouse.current.leftButton.wasPressedThisFrame) mouse = Record(point);
        if (Mouse.current.leftButton.isPressed && Moved(mouse, point)) mouse = default;
        if (Mouse.current.leftButton.wasReleasedThisFrame) { Release(mouse, point); mouse = default; }
    }

    private static bool Moved(Press press, Vector2 position)
    {
        // Scale the tap tolerance to the current display but cap it to avoid
        // treating short desktop drags as clicks.
        float pixels = Mathf.Clamp(Screen.height * .015f, 12f, 32f);
        return (position - press.position).sqrMagnitude > pixels * pixels;
    }

    private Press Record(Vector2 point) => new Press { target = Hit(point), position = point };
    private void Release(Press press, Vector2 point)
    {
        if (!press.target || Moved(press, point) || !CanRead()) return;
        if (Hit(point) == press.target) press.target.TryCollect(swimmer, View);
    }

    private JourneySeaTreasure Hit(Vector2 point)
    {
        if (OverUi(point) || !View) return null;
        var ray = View.ScreenPointToRay(point);
        var hits = Physics.RaycastAll(ray, 100f, ~0, QueryTriggerInteraction.Collide);
        float obstacleDistance = 100f;
        foreach (var hit in hits)
        {
            var col = hit.collider;
            if (!col || col.transform.IsChildOf(swimmer.player.transform) || col.isTrigger) continue;
            obstacleDistance = Mathf.Min(obstacleDistance, hit.distance);
        }

        // A 5x trigger can overlap neighbours or contain the camera. Unity
        // does not report Raycast hits for rays starting inside a collider.
        // On press/release only, use the rendered parts' bounds for an
        // accurate visible target while respecting the nearest solid obstacle.
        JourneySeaTreasure nearest = null;
        float nearestDistance = obstacleDistance;
        foreach (var treasure in FindObjectsByType<JourneySeaTreasure>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!treasure || treasure.Collected || !treasure.isActiveAndEnabled ||
                treasure.gameObject.scene != gameObject.scene || !treasure.visual) continue;
            foreach (var renderer in treasure.visual.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer.enabled || !renderer.bounds.IntersectRay(ray, out float distance) ||
                    distance < 0f || distance >= nearestDistance) continue;
                nearestDistance = distance; nearest = treasure;
            }
        }
        // The visual pick does not enlarge the strict player-to-root range.
        return nearest && nearest.InRange(swimmer) ? nearest : null;
    }

    private bool OverUi(Vector2 point)
    {
        if (!EventSystem.current) return false;
        uiHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, uiHits);
        foreach (var hit in uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            if (hit.gameObject.GetComponentInParent<Selectable>()) return true;
            if (hit.gameObject.GetComponentInParent<global::GameCreator.Runtime.Common.TouchStickLeft>()) return true;
        }
        return false;
    }

    private void OnApplicationFocus(bool focus) { if (!focus) { touches.Clear(); mouse = default; } }
    private void OnApplicationPause(bool paused) { if (paused) { touches.Clear(); mouse = default; } }
}
