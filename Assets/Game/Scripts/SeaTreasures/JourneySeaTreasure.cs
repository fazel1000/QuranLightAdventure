using System.Collections;
using UnityEngine;

// A scene-placed, one-time reward. All three treasure designs use this same
// collection rule and existing wallet/HUD, rather than a second points system.
[DisallowMultipleComponent, RequireComponent(typeof(SphereCollider))]
public sealed class JourneySeaTreasure : MonoBehaviour
{
    public const float InteractionDistance = 6f;
    public const int Reward = 100;
    [SerializeField, HideInInspector] private string collectibleId;
    [SerializeField, HideInInspector] private bool largeSizeApplied;
    [Tooltip("Only this child rotates, bobs and disappears. The root is the fixed interaction point.")]
    public Transform visual;
    [Tooltip("An optional glow material used by the pickup sparkles.")]
    public Material sparkleMaterial;
    [Min(0f)] public float bobHeight = .06f;
    public float rotationPerSecond = 20f;

    private SphereCollider pickCollider;
    private Vector3 homePosition, homeScale;
    private Quaternion homeRotation;
    private bool collected;
    private float phase;
    private string progressKey;
    private static AudioClip rewardChime;

    public bool Collected => collected;
    public string CollectibleId => collectibleId;

#if UNITY_EDITOR
    public void SetEditorId(string id) { collectibleId = id; }
    public bool LargeSizeApplied => largeSizeApplied;
    public void MarkLargeSizeApplied() { largeSizeApplied = true; }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { rewardChime = null; }

    private void Awake()
    {
        pickCollider = GetComponent<SphereCollider>();
        pickCollider.isTrigger = true; // Never obstruct walking or swimming.
        if (visual != null)
        {
            homePosition = visual.localPosition; homeScale = visual.localScale;
            homeRotation = visual.localRotation;
        }
        // Prefab instances receive independent IDs when saved in the editor.
        // An unsaved/handmade object also gets a deterministic fallback.
        string id = string.IsNullOrEmpty(collectibleId) ? FallbackIdentity(transform) : collectibleId;
        progressKey = JourneyPlayProgress.Key(gameObject.scene, "SeaTreasure." + id);
        phase = (GetInstanceID() & 1023) * .037f;
        collected = PlayerPrefs.GetInt(progressKey, 0) == 1;
        if (collected)
        {
            pickCollider.enabled = false;
            if (visual) visual.gameObject.SetActive(false);
            enabled = false; return;
        }
        JourneySeaTreasureInput.Ensure(gameObject.scene);
    }

    private static string FallbackIdentity(Transform node)
    {
        if (node == null) return "";
        return FallbackIdentity(node.parent) + "/" + node.GetSiblingIndex() + ":" + node.name;
    }

    private void Reset()
    {
        if (GetComponent<SphereCollider>() is SphereCollider col)
        { col.isTrigger = true; col.radius = .58f; }
    }

    private void Update()
    {
        if (collected || visual == null) return;
        if (!JourneySeaPoints.AnimateNearPlayer(transform)) return;
        float t = Time.time + phase;
        visual.localPosition = homePosition + Vector3.up * (Mathf.Sin(t * 1.8f) * bobHeight);
        visual.localRotation = homeRotation * Quaternion.Euler(0, t * rotationPerSecond, 0);
    }

    public bool InRange(JourneyPlayerSwimming swimmer)
    {
        if (collected || !isActiveAndEnabled || !pickCollider || !pickCollider.enabled ||
            !swimmer || !swimmer.isActiveAndEnabled || !swimmer.player || swimmer.player.IsDead ||
            JourneyRideSession.IsOccupied ||
            swimmer.gameObject.scene != gameObject.scene) return false;

        // Strictly less than 6 metres in world-space 3D, not screen distance.
        if ((swimmer.player.transform.position - transform.position).sqrMagnitude >=
            InteractionDistance * InteractionDistance) return false;

        // A treasure on dry land accidentally placed by a designer cannot award points.
        foreach (var water in JourneyWaterVolume.Active)
            if (water && water.gameObject.scene == gameObject.scene &&
                water.ContainsWaterAt(transform.position)) return true;
        return false;
    }

    internal bool TryCollect(JourneyPlayerSwimming swimmer, Camera view)
    {
        if (!InRange(swimmer) || PlayerPrefs.GetInt(progressKey, 0) == 1) return false;
        // Set the claim flag before awarding; JourneyCoinWallet saves the flag and
        // new balance together. Other touches in this frame cannot award twice.
        collected = true;
        pickCollider.enabled = false;
        PlayerPrefs.SetInt(progressKey, 1);
        LightBrushPuzzle receiver = null;
        foreach (var candidate in FindObjectsByType<LightBrushPuzzle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene)
            {
                if (receiver == null) receiver = candidate;
                if (candidate.isActiveAndEnabled) { receiver = candidate; break; }
            }
        if (receiver != null) receiver.AddCoins(Reward);
        else JourneyCoinWallet.Add(Reward);
        JourneySeaPoints.Show(swimmer.player.transform, view, Reward);
        JourneyReef.PearlReward(this);
        PlayChime();
        StartCoroutine(PickupEffect(view));
        return true;
    }

    private void PlayChime()
    {
        if (!rewardChime)
        {
            const int sampleRate = 24000;
            var samples = new float[(int)(sampleRate * .62f)];
            float[] tones = { 659.25f, 880f, 1318.51f };
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / sampleRate, v = 0f;
                for (int n = 0; n < tones.Length; n++)
                {
                    float age = t - n * .075f;
                    if (age < 0f) continue;
                    float envelope = Mathf.Min(1f, age / .008f) * Mathf.Exp(-age * 8f) *
                                     Mathf.Clamp01((.61f - t) / .025f);
                    float a = 2f * Mathf.PI * tones[n] * age;
                    v += (.20f * Mathf.Sin(a) + .038f * Mathf.Sin(a * 2f) +
                          .018f * Mathf.Sin(a * 3f)) * envelope;
                }
                samples[i] = v;
            }
            rewardChime = AudioClip.Create("Sea of Light - reward", samples.Length, 1, sampleRate, false);
            rewardChime.SetData(samples, 0);
        }
        // Brief, soft three-note reward. 2D so it remains clear through water reverb.
        var sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false; sound.spatialBlend = 0f; sound.volume = .72f;
        sound.PlayOneShot(rewardChime);
    }

    private IEnumerator PickupEffect(Camera view)
    {
        var labelObject = new GameObject("Sea Treasure +100");
        labelObject.transform.SetParent(transform, false);
        var label = labelObject.AddComponent<TextMesh>();
        label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center;
        label.characterSize = .20f; label.fontSize = 68;
        label.fontStyle = FontStyle.Bold; label.color = new Color(1f, .88f, .33f, 1f);
        label.text = "+100";
        labelObject.SetActive(false); // The player HUD now shows this reward.
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font) { label.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font.material; }

        const int sparkleCount = 8;
        var sparks = new Transform[sparkleCount];
        if (sparkleMaterial != null)
            for (int i = 0; i < sparkleCount; i++)
            {
                var spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var sparkCollider = spark.GetComponent<Collider>(); sparkCollider.enabled = false; Destroy(sparkCollider);
                spark.transform.SetParent(transform, false);
                spark.transform.localScale = Vector3.one * .065f;
                spark.GetComponent<Renderer>().sharedMaterial = sparkleMaterial;
                sparks[i] = spark.transform;
            }

        float elapsed = 0f; const float duration = .88f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            if (visual != null)
            {
                visual.localScale = homeScale * Mathf.Max(0f, 1f - t * 1.8f);
                visual.localPosition = homePosition + Vector3.up * (t * .32f);
            }
            labelObject.transform.position = transform.position + Vector3.up * ((largeSizeApplied ? 2.8f : .50f) + .80f * t);
            if (view) labelObject.transform.rotation = view.transform.rotation;
            label.color = new Color(1f, .88f, .33f, Mathf.Min(1f, (1f - t) * 3f));
            for (int i = 0; i < sparkleCount; i++)
                if (sparks[i])
                {
                    float angle = i * Mathf.PI * 2f / sparkleCount;
                    sparks[i].localPosition = new Vector3(Mathf.Cos(angle), .25f + t, Mathf.Sin(angle)) * (.13f + t * .55f);
                    sparks[i].localScale = Vector3.one * (.065f * (1f - t) + .008f);
                }
            yield return null;
        }
        Destroy(labelObject);
        foreach (var spark in sparks) if (spark) Destroy(spark.gameObject);
        if (visual) visual.gameObject.SetActive(false);
        enabled = false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(.15f,.95f,1f,.65f);
        Gizmos.DrawWireSphere(transform.position, InteractionDistance);
    }
}
