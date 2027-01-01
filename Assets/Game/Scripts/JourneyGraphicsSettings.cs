using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using TriForge;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[DefaultExecutionOrder(1100)]
public sealed class JourneyGraphicsSettings : MonoBehaviour
{
    private const float UnifiedAnimationSleepDistance = 50f;
    private const string PreferenceKey = "JourneyOfLight.Graphics.Mode";

    [Header("Graphic Panel")]
    [SerializeField] private Button highQualityButton;
    [SerializeField] private Button mediumQualityButton;

    [Header("Terrain targets")]
    [Tooltip("Assign the scene terrains here. Leave empty to use every active Terrain.")]
    [SerializeField] private Terrain[] targetTerrains = Array.Empty<Terrain>();

    [Header("Wind")]
    [Tooltip("Optional. If empty, all wind controllers in the scene are found automatically.")]
    [SerializeField] private TF_FFE_WindController[] windControllers = Array.Empty<TF_FFE_WindController>();

    [Header("Animation distance")]
    [Tooltip("Animations farther than this distance from the player are paused in both quality modes.")]
    [SerializeField, Min(1f)] private float animationPauseDistance = 40f;
    [Tooltip("Optional. Leave empty to find the scene object named Player automatically.")]
    [SerializeField] private Transform playerTransform;

    [Header("Optional objects shown only in high quality")]
    [Tooltip("Assign manually placed foliage or effects that should be hidden in Medium mode.")]
    [SerializeField] private GameObject[] highQualityOnlyObjects = Array.Empty<GameObject>();

    [Header("Medium terrain profile")]
    [SerializeField, Min(20f)] private float mediumTreeDistance = 120f;
    [SerializeField, Min(5f)] private float mediumTreeBillboardDistance = 30f;
    [SerializeField, Min(0)] private int mediumTreeMaximumFullLodCount = 15;
    [SerializeField, Min(10f)] private float mediumDetailDistance = 25f;
    [SerializeField, Range(0f, 1f)] private float mediumDetailDensity = 0.2f;
    [SerializeField, Min(0f)] private float mediumShadowDistance = 25f;
    [SerializeField] private Button veryLowQualityButton;
    public int Profile { get; private set; }
    public string ProfileName => Profile == 2 ? "Very Low" : Profile == 1 ? "Medium" : "High";
    public const string GroundGroup = "JourneyGround2048";
    private JourneyPerformanceMonitor monitor;
    [SerializeField] private bool mediumDisablesTerrainShadows = true;

    private readonly List<TerrainSnapshot> terrainSnapshots = new List<TerrainSnapshot>();
    private readonly List<WindSnapshot> windSnapshots = new List<WindSnapshot>();
    private readonly Dictionary<Animator, float> animatorSpeeds = new Dictionary<Animator, float>();
    private readonly Dictionary<Animation, float> legacyAnimationSpeeds = new Dictionary<Animation, float>();
    private UniversalRenderPipelineAsset pipelineAsset;
    private float highShadowDistance;
    private int highPixelLightCount;
    private int highShadowCascades;
    private int highAntiAliasing;
    private float highLodBias;
    private float highRenderScale = 1f;
    private bool initialized;
    private bool mediumMode;
    private float nextAnimationScanTime;

    private static JourneyGraphicsSettings current;
    public static bool MediumActive => current && current.mediumMode;
    public static float Limit(float original, float mediumLimit) =>
        MediumActive ? Mathf.Min(original, mediumLimit) : original;

    public static bool Distant(Vector3 point, float range)
    {
        if (!MediumActive) return false;
        if (!JourneyRideSession.TryGetObserverPosition(out Vector3 observer))
        {
            if (current.playerTransform) observer = current.playerTransform.position;
            else if (!JourneyQuranReader.TryGetPlayerPosition(out observer)) return false;
        }
        return (observer - point).sqrMagnitude > range * range;
    }

    public bool IsMediumMode => mediumMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
    }

    private void Awake()
    {
        CacheOriginalSettings();
        if (!TryGetComponent<JourneyPerformanceMonitor>(out _)) gameObject.AddComponent<JourneyPerformanceMonitor>();
        monitor = GetComponent<JourneyPerformanceMonitor>();
        ResolveButtons();
        if (mediumQualityButton && highQualityButton)
            veryLowQualityButton = monitor.CreateQualityControls(this, highQualityButton, mediumQualityButton, veryLowQualityButton);
        initialized = true;
        animationPauseDistance = UnifiedAnimationSleepDistance;

        int defaultProfile = Application.platform == RuntimePlatform.WindowsPlayer ? 0 : 1;
        ApplyMode(Mathf.Clamp(PlayerPrefs.GetInt(PreferenceKey, defaultProfile), 0, 2), false);
    }

    private void OnEnable()
    {
        current = this;
        SceneManager.sceneLoaded += SceneAdded;
        rebuildCache = true;
        nextAnimationScanTime = 0;
        if (!initialized) return;
        SubscribeButtons();
    }

    private void Start()
    {
        if (!initialized) return;
        SubscribeButtons();
        RefreshButtonState();
    }

    private void Update()
    {
        UpdateAnimationDistance();
    }

    private void LateUpdate()
    {
        // Wind controllers write these globals in Update. Writing zero here guarantees
        // that medium mode wins even when several controllers are present.
        if (mediumMode)
        {
            Shader.SetGlobalFloat("FFE_Wind_Strength", 0f);
            Shader.SetGlobalFloat("FFE_Leaf_Flutter", 0f);
            Shader.SetGlobalFloat("FFE_Wind_Speed", 0f);
            Shader.SetGlobalFloat("_WindStrength", 0f);
            Shader.SetGlobalFloat("_WindSpeed", 0f);
            Shader.SetGlobalFloat("_LeavesWindStrength", 0f);
            Shader.SetGlobalFloat("_LeavesWindSpeed", 0f);
        }
    }

    private void OnDisable()
    {
        if (veryLowQualityButton) veryLowQualityButton.onClick.RemoveListener(SelectVeryLowQuality);
        SceneManager.sceneLoaded -= SceneAdded;
        if (current == this) current = null;
        RestoreManaged();
        if (highQualityButton != null) highQualityButton.onClick.RemoveListener(SelectHighQuality);
        if (mediumQualityButton != null) mediumQualityButton.onClick.RemoveListener(SelectMediumQuality);
    }

    public void SelectHighQuality()
    {
        ApplyMode(0, true);
    }

    public void SelectMediumQuality()
    {
        ApplyMode(1, true);
    }

    public void ToggleQuality()
    {
        ApplyMode(mediumMode ? 0 : 1, true);
    }

    public void SelectVeryLowQuality() => ApplyMode(2, true);

    private void ApplyMode(int profile, bool savePreference)
    {
        monitor.BeforeQualityChange();
        monitor.ReleasePlayerOptions();
        Profile = profile;
        bool useMedium = profile != 0;
        mediumMode = useMedium;
        nextAnimationScanTime = 0f;

        if (useMedium)
        {
            ApplyMediumQuality();
        }
        else
        {
            ApplyHighQuality();
        }

        GetComponent<JourneyTreeQuality>()?.Apply(useMedium);
        SetHighQualityOnlyObjectsActive(!useMedium);
        if (TextureMipmapLimitGroups.HasGroup(GroundGroup))
        {
            var settings = QualitySettings.GetTextureMipmapLimitSettings(GroundGroup);
            settings.limitBiasMode = TextureMipmapLimitBiasMode.OverrideGlobalLimit;
            settings.limitBias = profile == 2 ? 1 : 0;
            QualitySettings.SetTextureMipmapLimitSettings(GroundGroup, settings);
        }
        monitor.ApplyPlayerOptions(this);
        RefreshButtonState();

        if (savePreference)
        {
            PlayerPrefs.SetInt(PreferenceKey, profile);
            PlayerPrefs.Save();
        }
    }

    private void CacheOriginalSettings()
    {
        highShadowDistance = QualitySettings.shadowDistance;
        highPixelLightCount = QualitySettings.pixelLightCount;
        highShadowCascades = QualitySettings.shadowCascades;
        highAntiAliasing = QualitySettings.antiAliasing;
        highLodBias = QualitySettings.lodBias;
        highRenderScale = 1f;

        pipelineAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipelineAsset != null) highRenderScale = pipelineAsset.renderScale;

        terrainSnapshots.Clear();
        foreach (Terrain terrain in GetTargetTerrains())
        {
            if (terrain == null) continue;
            terrainSnapshots.Add(new TerrainSnapshot(terrain));
        }

        windSnapshots.Clear();
        foreach (TF_FFE_WindController controller in GetWindControllers())
        {
            if (controller == null) continue;
            windSnapshots.Add(new WindSnapshot(controller));
        }
    }

    private void ResolveButtons()
    {
        if (highQualityButton == null)
            highQualityButton = FindButton("Near", "High", "High Quality", "با کیفیت");
        if (mediumQualityButton == null)
            mediumQualityButton = FindButton("Low Quality", "Away", "Medium", "Medium Quality", "کیفیت متوسط");
    }

    private bool rebuildCache;
    private readonly List<Animator> managed = new List<Animator>();
    private readonly List<Animation> legacy = new List<Animation>();
    private readonly List<ParticleSystem> scenery = new List<ParticleSystem>();
    private readonly HashSet<ParticleSystem> pausedFx = new HashSet<ParticleSystem>();
    private readonly List<AudioSource> ambience = new List<AudioSource>();
    private readonly HashSet<AudioSource> pausedLoops = new HashSet<AudioSource>();
    private float retryPlayer;

    private void SceneAdded(Scene scene, LoadSceneMode mode)
    {
        rebuildCache = true;
        nextAnimationScanTime = 0;
    }

    private bool Excluded(Component c) =>
        c.GetComponentInParent<JourneyRabbitGuide>(true) ||
        c.GetComponentInParent<JourneyBearGuide>(true) ||
        c.GetComponentInParent<JourneyOldManGuide>(true) ||
        c.GetComponentInParent<JourneyBoyGuide>(true) ||
        c.GetComponentInParent<JourneyChestQuiz>(true) ||
        c.GetComponentInParent<JourneySkeletonEnemy>(true) ||
        c.GetComponentInParent<JourneyRiderGuard>(true);

    private void Track(Animator a)
    {
        if (!Excluded(a) && !managed.Contains(a)) managed.Add(a);
    }

    // Runtime spawners can register a whole prefab without scanning other objects.
    public static void RegisterAnimations(GameObject root)
    {
        if (!current || !root || current.rebuildCache) return;
        foreach (var a in root.GetComponentsInChildren<Animator>(true)) current.Track(a);
        foreach (var a in root.GetComponentsInChildren<Animation>(true))
            if (!current.Excluded(a) && !current.legacy.Contains(a)) current.legacy.Add(a);
    }

    private void RestoreManaged()
    {
        foreach (var pair in animatorSpeeds)
            if (pair.Key && pair.Key.speed == 0f) pair.Key.speed = pair.Value;
        foreach (var pair in legacyAnimationSpeeds)
        {
            var a = pair.Key;
            if (!a || !a.clip) continue;
            var state = a[a.clip.name];
            if (state != null && state.speed == 0f) state.speed = pair.Value;
        }
        foreach (var ps in pausedFx)
            if (ps && ps.gameObject.activeInHierarchy && ps.isPaused) ps.Play(false);
        foreach (var sound in pausedLoops)
            if (sound && sound.isActiveAndEnabled) sound.UnPause();
        managed.Clear(); legacy.Clear(); animatorSpeeds.Clear(); legacyAnimationSpeeds.Clear();
        scenery.Clear(); pausedFx.Clear(); ambience.Clear(); pausedLoops.Clear();
    }

    private void IndexScene()
    {
        RestoreManaged();
        rebuildCache = false;
        foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!Excluded(a)) managed.Add(a);
        foreach (var a in FindObjectsByType<Animation>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!Excluded(a)) legacy.Add(a);
        // Only stationary ambient loops. Gameplay, dialogue, UI and weather own their effects.
        foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (ps.main.loop && ps.main.playOnAwake && !Excluded(ps) &&
                (!playerTransform || !ps.transform.IsChildOf(playerTransform)) &&
                !ps.GetComponentInParent<Canvas>(true) && !ps.GetComponentInParent<Rigidbody>(true) &&
                !ps.GetComponentInParent<JourneyFlyingCarpet>(true) && !ps.GetComponentInParent<JourneyRainCycle>(true))
                scenery.Add(ps);
        foreach (var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (a.loop && a.playOnAwake && a.spatialBlend > .9f && !Excluded(a) &&
                (!playerTransform || !a.transform.IsChildOf(playerTransform)) &&
                !a.GetComponentInParent<Rigidbody>(true) && !a.GetComponentInParent<JourneyRainCycle>(true))
                ambience.Add(a);
    }

    private void UpdateAnimationDistance()
    {
        if (Time.unscaledTime < nextAnimationScanTime) return;
        nextAnimationScanTime = Time.unscaledTime + .25f;
        if (!playerTransform && Time.unscaledTime >= retryPlayer)
        {
            retryPlayer = Time.unscaledTime + 2f;
            var player = GameObject.Find("Player");
            if (player) playerTransform = player.transform;
        }
        if (rebuildCache) IndexScene();
        if (!JourneyRideSession.TryGetObserverPosition(out Vector3 pos))
        {
            if (playerTransform) pos = playerTransform.position;
            else if (!JourneyQuranReader.TryGetPlayerPosition(out pos)) return;
        }
        float range = Limit(UnifiedAnimationSleepDistance, 30f);
        for (int i = managed.Count - 1; i >= 0; --i)
        {
            var a = managed[i];
            if (!a) { animatorSpeeds.Remove(a); managed.RemoveAt(i); continue; }
            if (!a.isActiveAndEnabled) continue;
            if ((!playerTransform || !a.transform.IsChildOf(playerTransform)) &&
                (a.transform.position - pos).sqrMagnitude > range * range)
            {
                if (a.speed > 0f) { animatorSpeeds[a] = a.speed; a.speed = 0f; }
            }
            else if (animatorSpeeds.TryGetValue(a, out float speed))
            {
                if (a.speed == 0f) a.speed = speed;
                animatorSpeeds.Remove(a);
            }
        }
        for (int i = legacy.Count - 1; i >= 0; --i)
        {
            var a = legacy[i];
            if (!a) { legacyAnimationSpeeds.Remove(a); legacy.RemoveAt(i); continue; }
            if (!a.isActiveAndEnabled || !a.clip) continue;
            var state = a[a.clip.name];
            if (state == null) continue;
            if ((!playerTransform || !a.transform.IsChildOf(playerTransform)) &&
                (a.transform.position - pos).sqrMagnitude > range * range)
            {
                if (state.speed > 0f) { legacyAnimationSpeeds[a] = state.speed; state.speed = 0f; }
            }
            else if (legacyAnimationSpeeds.TryGetValue(a, out float speed))
            {
                if (state.speed == 0f) state.speed = speed;
                legacyAnimationSpeeds.Remove(a);
            }
        }
        if (!mediumMode && pausedFx.Count == 0 && pausedLoops.Count == 0) return;
        foreach (var ps in scenery)
        {
            if (!ps || !ps.gameObject.activeInHierarchy) continue;
            if (mediumMode && (ps.transform.position - pos).sqrMagnitude > 25f * 25f)
            {
                if (ps.isPlaying) { ps.Pause(false); pausedFx.Add(ps); }
            }
            else if (pausedFx.Remove(ps) && ps.isPaused) ps.Play(false);
        }
        foreach (var sound in ambience)
        {
            if (!sound || !sound.isActiveAndEnabled) continue;
            if (mediumMode && (sound.transform.position - pos).sqrMagnitude > 30f * 30f)
            {
                if (sound.isPlaying) { sound.Pause(); pausedLoops.Add(sound); }
            }
            else if (pausedLoops.Remove(sound)) sound.UnPause();
        }
    }

    private Button FindButton(params string[] names)
    {
        Transform[] transforms = GetComponentsInChildren<Transform>(true);
        foreach (Transform item in transforms)
        {
            foreach (string name in names)
            {
                if (!string.Equals(item.name, name, StringComparison.OrdinalIgnoreCase)) continue;
                Button button = item.GetComponent<Button>();
                if (button != null) return button;
            }
        }

        return null;
    }

    private void SubscribeButtons()
    {
        if (veryLowQualityButton)
        {
            veryLowQualityButton.onClick.RemoveListener(SelectVeryLowQuality);
            veryLowQualityButton.onClick.AddListener(SelectVeryLowQuality);
        }
        if (highQualityButton != null)
        {
            highQualityButton.onClick.RemoveListener(SelectHighQuality);
            highQualityButton.onClick.AddListener(SelectHighQuality);
        }

        if (mediumQualityButton != null)
        {
            mediumQualityButton.onClick.RemoveListener(SelectMediumQuality);
            mediumQualityButton.onClick.AddListener(SelectMediumQuality);
        }
    }

    private void ApplyMediumQuality()
    {
        QualitySettings.shadowDistance = mediumShadowDistance;
        QualitySettings.pixelLightCount = 1;
        QualitySettings.shadowCascades = 0;
        QualitySettings.antiAliasing = 0;
        QualitySettings.lodBias = Mathf.Min(highLodBias, 0.75f);

        if (pipelineAsset != null) pipelineAsset.renderScale = Profile == 2 ? 0.4f : 0.5f;

        foreach (Terrain terrain in GetTargetTerrains())
        {
            if (terrain == null) continue;
            terrain.treeDistance = mediumTreeDistance;
            terrain.treeBillboardDistance = mediumTreeBillboardDistance;
            terrain.treeMaximumFullLODCount = mediumTreeMaximumFullLodCount;
            terrain.detailObjectDistance = mediumDetailDistance;
            terrain.detailObjectDensity = mediumDetailDensity;
            terrain.drawInstanced = SystemInfo.supportsInstancing;
            if (mediumDisablesTerrainShadows) terrain.shadowCastingMode = ShadowCastingMode.Off;
        }

        foreach (WindSnapshot snapshot in windSnapshots)
        {
            snapshot.Stop();
        }
    }

    private void ApplyHighQuality()
    {
        QualitySettings.shadowDistance = highShadowDistance;
        QualitySettings.pixelLightCount = highPixelLightCount;
        QualitySettings.shadowCascades = highShadowCascades;
        QualitySettings.antiAliasing = highAntiAliasing;
        QualitySettings.lodBias = highLodBias;

        if (pipelineAsset != null) pipelineAsset.renderScale = highRenderScale;

        foreach (TerrainSnapshot snapshot in terrainSnapshots)
        {
            if (snapshot.Terrain == null) continue;
            snapshot.Restore();
        }

        foreach (WindSnapshot snapshot in windSnapshots)
        {
            snapshot.Restore();
        }
    }

    private IEnumerable<Terrain> GetTargetTerrains()
    {
        if (targetTerrains != null && targetTerrains.Length > 0)
        {
            for (int i = 0; i < targetTerrains.Length; i++)
            {
                if (targetTerrains[i] != null) yield return targetTerrains[i];
            }

            yield break;
        }

        Terrain[] activeTerrains = Terrain.activeTerrains;
        for (int i = 0; i < activeTerrains.Length; i++)
        {
            if (activeTerrains[i] != null) yield return activeTerrains[i];
        }
    }

    private IEnumerable<TF_FFE_WindController> GetWindControllers()
    {
        if (windControllers != null && windControllers.Length > 0)
        {
            for (int i = 0; i < windControllers.Length; i++)
            {
                if (windControllers[i] != null) yield return windControllers[i];
            }

            yield break;
        }

        TF_FFE_WindController[] activeControllers = FindObjectsByType<TF_FFE_WindController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < activeControllers.Length; i++)
        {
            if (activeControllers[i] != null) yield return activeControllers[i];
        }
    }

    private void SetHighQualityOnlyObjectsActive(bool active)
    {
        foreach (var v in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (v.gameObject.scene == gameObject.scene && v.name == "Global Volume")
                v.gameObject.SetActive(Profile != 2);
        if (highQualityOnlyObjects == null) return;
        foreach (GameObject item in highQualityOnlyObjects)
        {
            if (item != null) item.SetActive(item.name == "Global Volume" ? Profile != 2 : active);
        }
    }

    private void RefreshButtonState()
    {
        if (highQualityButton != null) highQualityButton.interactable = mediumMode;
        if (mediumQualityButton != null) mediumQualityButton.interactable = Profile != 1;
        if (veryLowQualityButton) veryLowQualityButton.interactable = Profile != 2;
    }

    private sealed class TerrainSnapshot
    {
        public readonly Terrain Terrain;
        private readonly float treeDistance;
        private readonly float treeBillboardDistance;
        private readonly int treeMaximumFullLodCount;
        private readonly float detailObjectDistance;
        private readonly float detailObjectDensity;
        private readonly bool drawInstanced;
        private readonly ShadowCastingMode shadowCastingMode;

        public TerrainSnapshot(Terrain terrain)
        {
            Terrain = terrain;
            treeDistance = terrain.treeDistance;
            treeBillboardDistance = terrain.treeBillboardDistance;
            treeMaximumFullLodCount = terrain.treeMaximumFullLODCount;
            detailObjectDistance = terrain.detailObjectDistance;
            detailObjectDensity = terrain.detailObjectDensity;
            drawInstanced = terrain.drawInstanced;
            shadowCastingMode = terrain.shadowCastingMode;
        }

        public void Restore()
        {
            Terrain.treeDistance = treeDistance;
            Terrain.treeBillboardDistance = treeBillboardDistance;
            Terrain.treeMaximumFullLODCount = treeMaximumFullLodCount;
            Terrain.detailObjectDistance = detailObjectDistance;
            Terrain.detailObjectDensity = detailObjectDensity;
            Terrain.drawInstanced = drawInstanced;
            Terrain.shadowCastingMode = shadowCastingMode;
        }
    }

    private sealed class WindSnapshot
    {
        private readonly TF_FFE_WindController controller;
        private readonly float windStrength;
        private readonly float leafFlutterStrength;
        private readonly float windSpeed;

        public WindSnapshot(TF_FFE_WindController controller)
        {
            this.controller = controller;
            windStrength = controller.WindStrength;
            leafFlutterStrength = controller.LeafFlutterStrength;
            windSpeed = controller.WindSpeed;
        }

        public void Stop()
        {
            if (controller == null) return;
            controller.WindStrength = 0f;
            controller.LeafFlutterStrength = 0f;
            controller.WindSpeed = 0f;
        }

        public void Restore()
        {
            if (controller == null) return;
            controller.WindStrength = windStrength;
            controller.LeafFlutterStrength = leafFlutterStrength;
            controller.WindSpeed = windSpeed;
        }
    }
}
