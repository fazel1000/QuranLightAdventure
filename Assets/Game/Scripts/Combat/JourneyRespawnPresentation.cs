using GameCreator.Runtime.Characters;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Allocated only on death. Two inexpensive overlay images; no post-processing,
// additional camera, RenderTexture, or per-frame object creation.
internal sealed class JourneyRespawnPresentation
{
    private readonly GameObject root;
    private readonly Image shade;
    private readonly RawImage vignette;
    private readonly Texture2D texture;
    public JourneyRespawnPresentation(Transform owner)
    {
        root = new GameObject("Journey Cinematic Revival", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        shade = Make<Image>("Black fade");
        shade.raycastTarget = true; // Block all pointer input until the player is ready.
        vignette = Make<RawImage>("Soft edge vignette");
        vignette.raycastTarget = false;
        const int size = 64;
        texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        texture.name = "Journey revival soft vignette";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f, 1.2f, Mathf.Sqrt(u*u + v*v)));
                pixels[y * size + x] = new Color32(0,0,0,(byte)Mathf.RoundToInt(edge * 255f));
            }
        texture.SetPixels32(pixels); texture.Apply(false, true);
        vignette.texture = texture;
        Fade(0f);
    }

    private T Make<T>(string name) where T : Graphic
    {
        var item = new GameObject(name, typeof(RectTransform));
        item.transform.SetParent(root.transform, false);
        var rect = (RectTransform)item.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return item.AddComponent<T>();
    }
    public void Fade(float amount)
    {
        amount = Mathf.Clamp01(amount);
        shade.color = new Color(.008f,.012f,.019f,amount);
        vignette.color = new Color(0f,0f,0f, Mathf.Sin(amount * Mathf.PI * .5f) * (1f - amount) * .95f);
    }
    public void Dispose()
    {
        if (root) { root.SetActive(false); Object.Destroy(root); }
        if (texture) Object.Destroy(texture);
    }

    // Use actual ground/capsule checks rather than an arbitrary teleport. This
    // runs once per death and has no Update or persistent physics queries.
    public static bool TryNearby(Character player, Vector3 origin, float desired, Scene scene, out Vector3 result)
    {
        result = origin;
        float radius = Mathf.Max(.22f, player.Motion.Radius);
        float height = Mathf.Max(radius * 2f, player.Motion.Height);
        float best = float.NegativeInfinity;
        float distance = Mathf.Max(5f, desired);
        float[] rings = { distance, distance + 5f, Mathf.Max(4f,distance - 5f), distance * .65f, distance * .35f, 3f, distance + 15f, distance + 35f };
        var hits = new RaycastHit[32];
        var overlaps = new Collider[32];
        var birds = Object.FindObjectsByType<JourneyEmberwing>(FindObjectsSortMode.None);
        float startAngle = Random.Range(0f, 360f);
        // Expand to shorter distances only when a good preferred-ring site is unavailable.
        foreach (float ring in rings)
        {
            for (int i = 0; i < 20; i++)
            {
                Vector3 search = origin + Quaternion.Euler(0f, startAngle + 18f*i, 0f) * Vector3.forward * ring;
                int count = Physics.RaycastNonAlloc(search + Vector3.up*30f, Vector3.down, hits, 75f, ~0, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) continue;
                // Choose the uppermost terrain surface, not rooftops or vehicle/prop tops.
                int chosen = -1;
                float closest = float.PositiveInfinity;
                for (int j = 0; j < count; j++)
                {
                    var hit = hits[j];
                    if (!hit.collider || hit.collider.gameObject.scene != scene ||
                        !(hit.collider is TerrainCollider) || hit.normal.y < .78f || hit.distance >= closest) continue;
                    chosen = j; closest = hit.distance;
                }
                if (chosen < 0) continue;
                Vector3 feet = hits[chosen].point + Vector3.up*.06f;
                if (Mathf.Abs(feet.y-origin.y)>18f || JourneyPitHazard.FindBlocking(feet, scene)) continue;
                bool wet = false;
                foreach (var water in JourneyWaterVolume.Active)
                    if (water && water.gameObject.scene == scene && water.ContainsHorizontal(feet) && feet.y < water.SurfaceY+.25f) { wet = true; break; }
                if (wet) continue;
                float clearance = radius+.12f;
                int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up*(clearance+.05f),
                    feet + Vector3.up*Mathf.Max(clearance+.05f,height-clearance), clearance, overlaps, ~0, QueryTriggerInteraction.Ignore);
                if (n == overlaps.Length) continue;
                bool blocked = false;
                for (int j = 0; j < n; j++)
                    if (overlaps[j] && overlaps[j] != hits[chosen].collider && !overlaps[j].transform.IsChildOf(player.transform))
                    { blocked = true; break; }
                if (blocked) continue;
                // Prefer land outside hostile engagement ranges.
                float safety = 30f;
                foreach (var enemy in JourneySkeletonEnemy.ActiveEnemies)
                    if (enemy && !enemy.IsDead && enemy.gameObject.scene == scene)
                        safety = Mathf.Min(safety, Vector3.Distance(enemy.transform.position, feet) - Mathf.Max(8f, enemy.detectionDistance));
                foreach (var bird in birds)
                    if (bird && bird.gameObject.scene == scene && bird.isActiveAndEnabled)
                        safety = Mathf.Min(safety, Vector3.Distance(bird.transform.position, feet) - bird.EngagementRadius);
                if (safety < 3f) continue;
                float score = safety - Mathf.Abs(ring-distance)*1.6f - Mathf.Abs(feet.y-origin.y)*.4f;
                if (score > best) { best = score; result = feet; }
            }
            if (best > 8f && ring >= distance-5f) return true;
        }
        return best > float.NegativeInfinity;
    }
}
