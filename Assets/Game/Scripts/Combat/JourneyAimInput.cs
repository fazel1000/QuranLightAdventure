using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class JourneyAimInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
{
    internal JourneyStarBall owner;
    int finger = int.MinValue;
    Vector2 start, delta;
    float began;
    bool dragged;
    internal bool Held => finger != int.MinValue;
    internal bool Manual => Held && (dragged || Time.unscaledTime - began > .23f);
    internal bool Cancelled => dragged && delta.magnitude < Screen.height * .025f;
    // Reach both edges even when the button is close to the right/bottom bezel.
    static float Offset(float from,float travel,float size)
    {
        float room=travel>0 ? size-from : from;
        float gain=Mathf.Max(3.1f,size*.52f/Mathf.Max(1f,room));
        return Mathf.Clamp(size*.5f+travel*gain,0,size-1);
    }
    internal Vector2 Point => new Vector2(Offset(start.x,delta.x,Screen.width),Offset(start.y,delta.y,Screen.height));
    public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold = false; }
    public void OnPointerDown(PointerEventData e)
    {
        if (Held || e.button != PointerEventData.InputButton.Left || !GetComponent<Button>().IsInteractable()) return;
        finger=e.pointerId;
        start=e.position;
        delta=Vector2.zero;
        began=Time.unscaledTime;
        dragged=false;
    }
    public void OnDrag(PointerEventData e)
    {
        if (finger!=e.pointerId) return;
        delta=e.position-start;
        if (delta.magnitude>Mathf.Max(9,Screen.height*.032f)) dragged=true;
    }
    public void OnPointerUp(PointerEventData e)
    {
        if (finger!=e.pointerId) return;
        OnDrag(e);
        bool auto=!Manual, cancel=Cancelled;
        Cancel();
        if (!cancel && owner) owner.ReleaseAim(Point, auto);
    }
    internal void Cancel() { finger=int.MinValue; dragged=false; }
    void OnDisable() => Cancel();
    void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
}
