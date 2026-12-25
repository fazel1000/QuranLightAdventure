using UnityEngine;

// A small reusable flight pool. Every segment is swept, including the last frame.
internal sealed class JourneyBallFlight
{
    internal const float Radius = .105f;
    internal bool Busy { get; private set; }
    private readonly GameObject ball;
    private readonly MeshRenderer surface;
    private readonly TrailRenderer trail;
    private readonly Transform[] sparks = new Transform[7];
    private readonly JourneyStarBall owner;
    private readonly RaycastHit[] hits = new RaycastHit[48];
    private readonly Collider[] overlaps = new Collider[24];
    private JourneySkeletonEnemy target;
    internal JourneyReef.Animal SeaLock;
    private Vector3 origin, destination, contact;
    private float elapsed, duration, arc;
    private bool impacted, precise;

    internal static GameObject Sphere(Material material, Transform parent, float diameter)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var collider = obj.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        obj.name = "Star Ball";
        obj.layer = 2;
        obj.transform.SetParent(parent, false);
        obj.transform.localScale = Vector3.one * diameter;
        var renderer = obj.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return obj;
    }

    internal JourneyBallFlight(JourneyStarBall source, Transform pool, Material material, Material ribbon)
    {
        owner = source;
        ball = Sphere(material, pool, Radius * 2f);
        surface = ball.GetComponent<MeshRenderer>();
        trail = ball.AddComponent<TrailRenderer>();
        trail.sharedMaterial = ribbon;
        trail.time = .14f;
        trail.minVertexDistance = .045f;
        trail.startWidth = .145f;
        trail.endWidth = .008f;
        trail.startColor = new Color(1f, .81f, .14f, .95f);
        trail.endColor = new Color(.15f, .86f, 1f, 0f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        for (int i = 0; i < sparks.Length; i++)
        {
            sparks[i] = Sphere(material, pool, .05f).transform;
            sparks[i].gameObject.SetActive(false);
        }
        ball.SetActive(false);
    }

    internal void Launch(Vector3 from, Vector3 to, JourneySkeletonEnemy enemy, bool accurate)
    {
        origin = from;
        destination = to;
        target = enemy;
        precise = accurate;
        elapsed = 0f;
        impacted = false;
        Busy = true;
        float range = Vector3.Distance(from, to);
        duration = Mathf.Clamp(range / 24f, .1f, 2.8f);
        arc = Mathf.Min(2.4f, range * .065f);
        ball.transform.position = from;
        ball.SetActive(true);
        surface.enabled = true;
        trail.Clear();
        trail.emitting = true;
        // A sweep alone misses colliders already touching the hand.
        int count = Physics.OverlapSphereNonAlloc(from, Radius, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!overlaps[i].transform.IsChildOf(owner.transform)) { Impact(overlaps[i]); break; }
    }

    internal void Tick(float dt)
    {
        if (!Busy || dt <= 0f) return;
        elapsed += dt;
        if (impacted)
        {
            float t = Mathf.Clamp01(elapsed / .24f);
            for (int i = 0; i < sparks.Length; i++)
            {
                float angle = 2.4f * i;
                Vector3 dir = new Vector3(Mathf.Cos(angle), .4f + Mathf.Sin(angle), Mathf.Sin(angle * 2f));
                sparks[i].position = contact + dir * (.4f * t * (2f - t)) + Vector3.down * (.32f * t * t);
                sparks[i].localScale = new Vector3(.045f, .09f, .045f) * (1f - t);
                if (t >= 1f) sparks[i].gameObject.SetActive(false);
            }
            if (t >= 1f) { Busy = false; ball.SetActive(false); }
            return;
        }

        float u = Mathf.Clamp01(elapsed / duration);
        if (target && !target.IsDead)
            destination = Vector3.MoveTowards(destination, target.HitPoint, dt * 7f);
        Vector3 next = Vector3.Lerp(origin, destination, u) + Vector3.up * (4f * arc * u * (1f - u));
        Vector3 pos = ball.transform.position;
        if(SeaLock!=null)
        {
            // Keep the normal wall sweep and hit test. Never award just for locking.
            if(!SeaLock.Available || elapsed>3f) { Impact(null); return; }
            destination=SeaLock.Pos;
            next=Vector3.MoveTowards(pos,destination,24f*dt);
            u=(next-destination).sqrMagnitude<.000001f?1f:0f;
        }
        Vector3 delta = next - pos;
        float distance = delta.magnitude;
        Collider first = null;
        if (distance > .00001f)
        {
            int n = Physics.SphereCastNonAlloc(pos, Radius, delta / distance, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(owner.transform) || hits[i].distance >= nearest) continue;
                first = hits[i].collider;
                nearest = hits[i].distance;
            }
            float travel = Mathf.Min(distance, nearest);
            var animal = JourneyReef.Trace(owner.gameObject.scene, new Ray(pos, delta / distance), ref travel, Radius);
            if (animal != null && animal.Strike())
            {
                ball.transform.position = pos + delta * (travel / distance);
                Impact(null);
                return;
            }
            if (first) next = pos + delta * (nearest / distance);
        }
        ball.transform.position = next;
        ball.transform.Rotate(360f * dt, 150f * dt, 0f);
        if (first || u >= 1f) Impact(first);
    }

    private void Impact(Collider other)
    {
        impacted = true;
        contact = ball.transform.position;
        surface.enabled = false;
        trail.emitting = false;
        elapsed = 0f;
        foreach (var spark in sparks)
        {
            spark.position = contact;
            spark.localScale = Vector3.one * .05f;
            spark.gameObject.SetActive(true);
        }
        if (other)
        {
            var struck=other.GetComponentInParent<JourneySkeletonEnemy>();
            owner.Contact(struck,precise && struck==target);
        }
    }
}
