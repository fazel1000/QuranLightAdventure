using UnityEngine;

[DisallowMultipleComponent]
public sealed class JourneyQuranShrine : MonoBehaviour
{
    [Header("Book reference (the rotating Quran remains untouched)")]
    public JourneyQuranReader reader;
    // Per-instance migration marker; running the art setup twice must not scale twice.
    [HideInInspector] public bool cartoonDoubleFootprintApplied;
    [Header("Art references")]
    public Transform stoneRoot;
    public Transform effectsRoot;
    public Transform groundGlow;
    public Transform outerHalo;
    public Transform innerHalo;
    public Transform lightVeil;
    public ParticleSystem sparks;

    [Header("Mobile performance")]
    // Shares the exact 70 m player distance with JourneyQuranReader.
    [Range(-45f, 45f)] public float outerRevolutionsDegrees = 8f;
    [Range(-45f, 45f)] public float innerRevolutionsDegrees = -13f;

    private void OnEnable()
    {
        RefreshEffects();
    }

    private void RefreshEffects()
    {
        if (!effectsRoot) return;
        // Use the book position (not the camera or the lower pedestal pivot)
        // so the book and its light effects cross the same 70 m boundary.
        Vector3 anchor = reader ? reader.transform.position : transform.position;
        bool show = (!reader || reader.gameObject.activeInHierarchy) &&
            JourneyQuranReader.IsWithinAnimationDistance(anchor);
        if (effectsRoot.gameObject.activeSelf != show)
            effectsRoot.gameObject.SetActive(show);
    }

    private void Update()
    {
        if (!effectsRoot) return;
        RefreshEffects();
        if (!effectsRoot.gameObject.activeSelf) return;
        if (outerHalo) outerHalo.Rotate(Vector3.up, outerRevolutionsDegrees * Time.deltaTime, Space.Self);
        if (innerHalo) innerHalo.Rotate(Vector3.up, innerRevolutionsDegrees * Time.deltaTime, Space.Self);
    }
}
