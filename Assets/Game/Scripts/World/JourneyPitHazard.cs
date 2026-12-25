using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// A terrain depression, not a physical collider. It never interferes with
// throwing stones at the existing statue or with the surrounding scenery.
[DisallowMultipleComponent]
public sealed class JourneyPitHazard : MonoBehaviour
{
    public JourneyPlayerCombat combat;
    public Transform statue;
    public Transform escapePoint;
    [Min(5f)] public float radius = 25f;
    [Tooltip("World-space Y just below the surrounding terrain lip.")]
    public float rimHeight = 37f;
    [Min(0f)] public float respawnPadding = 3f;
    [Min(.25f)] public float secondsBeforeRevival = 2.5f;
    private float enteredAt = -1f;
    private float nextCheck;
    private static readonly HashSet<JourneyPitHazard> Active = new HashSet<JourneyPitHazard>();

    public Vector3 Center => statue ? statue.position : transform.position;
    public float ExclusionRadius => Mathf.Max(5f,radius) + Mathf.Max(0f,respawnPadding);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() { Active.Clear(); }
    private void OnEnable() { Active.Add(this); enteredAt = -1f; nextCheck = 0f; }
    private void OnDisable() { Active.Remove(this); enteredAt = -1f; }

    private float HorizontalDistanceSquared(Vector3 position)
    {
        Vector3 offset = position - Center;
        offset.y = 0f;
        return offset.sqrMagnitude;
    }

    public bool Excludes(Vector3 feet) => HorizontalDistanceSquared(feet) <= ExclusionRadius * ExclusionRadius;
    private bool InsideBelowRim(Vector3 feet) =>
        feet.y < rimHeight && HorizontalDistanceSquared(feet) <= radius * radius;

    public static JourneyPitHazard FindBlocking(Vector3 feet, Scene scene)
    {
        foreach (var pit in Active)
            if (pit && pit.gameObject.scene == scene && pit.Excludes(feet)) return pit;
        return null;
    }

    private void Update()
    {
        if (!combat || !combat.WorldGameplayActive || JourneyPlayerCombat.IsRespawning ||
            JourneyRideSession.IsOccupied)
        { enteredAt = -1f; return; }

        // Cheap radius/height check five times per second, no Physics query.
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + .2f;
        if (!combat.player || !InsideBelowRim(combat.player.Feet))
        { enteredAt = -1f; return; }
        if (enteredAt < 0f) enteredAt = Time.time;
        if (Time.time - enteredAt < secondsBeforeRevival) return;
        enteredAt = -1f;
        combat.TryRespawnFromPit(this);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Center;
        center.y = rimHeight;
        Gizmos.color = new Color(1f,.42f,.14f,.95f);
        DrawCircle(center, radius);
        Gizmos.color = new Color(1f,.84f,.20f,.95f);
        DrawCircle(center, ExclusionRadius);
        if (escapePoint)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(center, escapePoint.position);
            Gizmos.DrawWireSphere(escapePoint.position, .8f);
        }
    }
    private static void DrawCircle(Vector3 center, float r)
    {
        for (int i = 0; i < 64; i++)
        {
            Vector3 a = Quaternion.Euler(0f,i*360f/64f,0f)*Vector3.forward*r;
            Vector3 b = Quaternion.Euler(0f,(i+1)*360f/64f,0f)*Vector3.forward*r;
            Gizmos.DrawLine(center+a, center+b);
        }
    }
}
