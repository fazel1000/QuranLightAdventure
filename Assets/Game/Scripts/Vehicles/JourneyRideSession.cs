using UnityEngine;

// One player can control only one car, drone, helicopter or submarine at a time.
public static class JourneyRideSession
{
    private static Object owner;
    private static Transform observer;
    public static bool IsOccupied => owner != null;
    public static bool BusyFor(Object requester) => owner != null && owner != requester;
    public static bool TryAcquire(Object requester, Transform positionAnchor = null)
    {
        if (requester == null || BusyFor(requester)) return false;
        owner = requester; observer = positionAnchor; return true;
    }
    // Vehicle controllers intentionally disable Character; distance checks use
    // the active passenger seat instead of depending on Character.enabled.
    public static bool TryGetObserverPosition(out Vector3 position)
    {
        if (owner && observer) { position = observer.position; return true; }
        position = default; return false;
    }
    public static void Release(Object requester)
    { if (owner == requester) { owner = null; observer = null; } }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { owner = null; observer = null; }
}
