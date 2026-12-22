using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Pointer-only gameplay control, using the existing UI EventSystem on mouse and touch.
[RequireComponent(typeof(Button))]
public sealed class JourneyNoorPulseInput : MonoBehaviour, IPointerDownHandler,
    IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
{
    internal JourneyNoorPulse owner;
    private const int NoPointer = int.MinValue;
    private int pointer = NoPointer;
    private Vector2 origin, delta;
    private bool dragged;
    internal bool Held => pointer != NoPointer;
    internal bool Cancelled => dragged && delta.magnitude < Mathf.Max(8f, Screen.height * .020f);
    internal Vector2 Point => dragged
        ? new Vector2(Map(origin.x, delta.x, Screen.width), Map(origin.y, delta.y, Screen.height))
        : new Vector2(Screen.width * .5f, Screen.height * .5f);

    private static float Map(float from, float travel, float screen)
    {
        float room = travel >= 0f ? screen - from : from;
        return Mathf.Clamp(screen * .5f + travel * Mathf.Max(2.6f, screen * .52f / Mathf.Max(1f, room)), 0f, screen - 1f);
    }

    public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold = false; }
    public void OnPointerDown(PointerEventData e)
    {
        if (Held || e.button != PointerEventData.InputButton.Left || !owner || !owner.CanFire) return;
        pointer = e.pointerId; origin = e.position; delta = Vector2.zero; dragged = false;
    }
    public void OnDrag(PointerEventData e)
    {
        if (pointer != e.pointerId) return;
        delta = e.position - origin;
        if (delta.magnitude >= Mathf.Max(10f, Screen.height * .025f)) dragged = true;
    }
    public void OnPointerUp(PointerEventData e)
    {
        if (pointer != e.pointerId) return;
        OnDrag(e);
        Vector2 point = Point; bool cancelled = Cancelled;
        Cancel();
        if (!cancelled && owner) owner.ReleasePulse(point);
    }
    internal void Cancel() { pointer = NoPointer; dragged = false; delta = Vector2.zero; }
    private void OnDisable() => Cancel();
    private void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
    private void OnApplicationPause(bool paused) { if (paused) Cancel(); }
}
