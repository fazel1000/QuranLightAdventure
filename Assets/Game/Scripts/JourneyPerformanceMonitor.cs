using System;
using System.Collections.Generic;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

// Installed by the gameplay graphics controller. No persistent scene objects or network access.
[DisallowMultipleComponent]
public sealed class JourneyPerformanceMonitor : MonoBehaviour
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    JourneyGraphicsSettings graphics;
    RectTransform stars;
    Canvas hud, overlay;
    Text title, details, status, action;
    Font font;
    int taps;
    double lastTap;
    bool visible, recording, skipFrame, mixed;
    string firstProfile;
    ProfilerRecorder triangles, draws, passes, memory;
    readonly FrameTiming[] timings = new FrameTiming[1];
    FrameStats total, window;
    StringBuilder csv;
    string lastSummary, notice;
    double noticeUntil;
    int lastWidth, lastHeight;
    Rect safe;
    RectTransform panel;

    // 0.1 ms bins with exact elapsed sums. The overflow bin retains long stalls.
    sealed class FrameStats
    {
        readonly int[] count = new int[5001];
        readonly double[] sums = new double[5001];
        public int Frames { get; private set; }
        public double Seconds { get; private set; }
        public double Fps => Seconds > 0 ? Frames / Seconds : 0;
        public double WorstMs { get; private set; }
        int top;
        public void Add(double seconds)
        {
            int bin = Math.Min(5000, (int)(seconds * 10000));
            top = Math.Max(bin, top);
            count[bin]++;
            sums[bin] += seconds;
            Frames++;
            Seconds += seconds;
            WorstMs = Math.Max(WorstMs, seconds * 1000);
        }
        public double Low()
        {
            int needed = (Frames + 99) / 100;
            int remaining = needed;
            double time = 0;
            for (int i = top; i >= 0 && remaining > 0; --i)
            {
                if (count[i] == 0) continue;
                int take = Math.Min(remaining, count[i]);
                time += sums[i] * take / count[i];
                remaining -= take;
            }
            return time > 0 ? needed / time : 0;
        }
        public void Clear()
        {
            Array.Clear(count, 0, top + 1);
            Array.Clear(sums, 0, top + 1);
            top = Frames = 0;
            Seconds = WorstMs = 0;
        }
    }

    void Awake() => graphics = GetComponent<JourneyGraphicsSettings>();

    void Start()
    {
        FindStars();
        if (graphics && playerOwner == this && playerOff.Count > 0)
        {
            // Re-scan after scene Awake/OnEnable has spawned gameplay actors and FX.
            ReleasePlayerOptions();
            ApplyPlayerOptions(graphics);
        }
    }

    void FindStars()
    {
        var go = GameObject.Find("Coin And Score BG");
        if (!go) return;
        stars = go.transform as RectTransform;
        hud = go.GetComponentInParent<Canvas>();
    }

    bool ToggleRequested()
    {
#if ENABLE_INPUT_SYSTEM
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && keyboard.f8Key.wasPressedThisFrame) return true;
        var screen = UnityEngine.InputSystem.Touchscreen.current;
        if (screen != null && screen.primaryTouch.press.wasPressedThisFrame)
            return Tap(screen.primaryTouch.position.ReadValue());
        var mouse = UnityEngine.InputSystem.Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame && Tap(mouse.position.ReadValue());
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F8)) return true;
        if (Input.touchCount > 0)
        {
            var touch = Input.GetTouch(0);
            return touch.phase == TouchPhase.Began && Tap(touch.position);
        }
        return Input.GetMouseButtonDown(0) && Tap(Input.mousePosition);
#else
        return false;
#endif
    }

    bool Tap(Vector2 position)
    {
        if (!stars || !hud) FindStars();
        if (!stars || !hud || !stars.gameObject.activeInHierarchy) return false;
        var root = hud.rootCanvas;
        var cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        if (!RectTransformUtility.RectangleContainsScreenPoint(stars, position, cam))
        {
            taps = 0;
            return false;
        }
        double now = Time.realtimeSinceStartupAsDouble;
        if (now - lastTap > 0.6) taps = 0;
        lastTap = now;
        if (++taps < 5) return false;
        taps = 0;
        return true;
    }

    void Update()
    {
        if (ToggleRequested())
        {
            if (visible) Hide(); else if (!advanced || !advanced.gameObject.activeInHierarchy) Show();
            return;
        }
        if (!visible) return;
        if (lastWidth != Screen.width || lastHeight != Screen.height || safe != Screen.safeArea) Layout();
        FrameTimingManager.CaptureFrameTimings();
        if (skipFrame) { skipFrame = false; return; }
        double dt = Time.unscaledDeltaTime;
        if (dt <= 0) return;
        total.Add(dt);
        window.Add(dt);
        mixed |= firstProfile != graphics.ProfileName;
        if (recording && total.Seconds >= 60) Finish("60s");
        else if (window.Seconds >= 0.5) Refresh();
    }

    static ProfilerRecorder Counter(ProfilerCategory category, string name)
    {
        try { return ProfilerRecorder.StartNew(category, name, 1); }
        catch (Exception) { return default; }
    }

    void Show()
    {
        if (!overlay) Build();
        overlay.gameObject.SetActive(true);
        Layout();
        if (owner && owner != this) owner.Hide();
        owner = this;
        visible = true;
        PaintTools();
        triangles = Counter(ProfilerCategory.Render, "Triangles Count");
        draws = Counter(ProfilerCategory.Render, "Draw Calls Count");
        passes = Counter(ProfilerCategory.Render, "SetPass Calls Count");
        memory = Counter(ProfilerCategory.Memory, "System Used Memory");
        ResetSample();
        status.text = "LIVE   /   Tap START for a timed run";
    }

    void ResetSample()
    {
        total.Clear();
        window.Clear();
        mixed = false;
        firstProfile = graphics.ProfileName;
        skipFrame = true;
        mainSum = renderSum = gpuSum = 0;
        mainN = renderN = gpuN = 0;
        title.text = "FPS   ...";
        title.color = Color.white;
        details.text = "Sampling...";
        notice = null;
    }

    void Hide()
    {
        if (!visible) return;
        if (recording) Finish("hidden");
        RestoreTests();
        if (tools) tools.gameObject.SetActive(false);
        if (owner == this) owner = null;
        visible = false;
        if (overlay) overlay.gameObject.SetActive(false);
        triangles.Dispose();
        draws.Dispose();
        passes.Dispose();
        memory.Dispose();
    }

    void OnDisable() => Hide();
    void OnDestroy() { Hide(); ReleasePlayerOptions(); if (overlay) Destroy(overlay.gameObject); }
    void OnApplicationPause(bool paused)
    {
        if (paused && visible)
        {
            if (recording) Finish("paused");
            RestoreTests();
            BeginLive("Paused / tests reset");
        }
        skipFrame = true;
        taps = 0;
    }

    string Mode => mixed ? "Mixed" : firstProfile;
    static string N(double n) => n.ToString("0.0", Inv);
    static string Ms(double n) => n > 0 && !double.IsInfinity(n) ? N(n) : "N/A";
    static long Read(ProfilerRecorder r) => r.Valid && r.Count > 0 ? r.LastValue : -1;
    static string Count(long n) => n >= 0 ? n.ToString(Inv) : "N/A";

    void Refresh()
    {
        if (window.Frames == 0) return;
        double fps = window.Fps;
        string low = total.Frames >= 100 ? N(total.Low()) : "N/A";
        bool timed = FrameTimingManager.GetLatestTimings(1, timings) > 0;
        string cpu = timed ? Ms(timings[0].cpuFrameTime) : "N/A";
        string gpu = timed ? Ms(timings[0].gpuFrameTime) : "N/A";
        double mainMs = timed ? timings[0].cpuMainThreadFrameTime : 0;
        double renderMs = timed ? timings[0].cpuRenderThreadFrameTime : 0;
        double gpuMs = timed ? timings[0].gpuFrameTime : 0;
        string wait = timed ? Ms(timings[0].cpuMainThreadPresentWaitTime) : "N/A";
        int cameras = Camera.allCamerasCount;
        string tri = Count(Read(triangles)), dc = Count(Read(draws)), sp = Count(Read(passes));
        long bytes = Read(memory);
        string ram = bytes > 0 ? N(bytes / 1048576.0) : "N/A";
        string quality = graphics.ProfileName;
        title.text = "FPS  " + N(fps) + "     /     " + quality;
        title.color = fps >= 50 ? new Color(.4f, 1, .6f) : fps >= 30 ? Color.yellow :
            fps >= 20 ? new Color(1, .58f, .15f) : new Color(1, .32f, .32f);
        details.text = $"Avg  {N(total.Fps)}      1% low  {low}\nFrame  {N(1000 / fps)} ms\n" +
            $"CPU  {cpu}    GPU  {gpu} ms\n" +
            $"Main  {Ms(mainMs)}   Render  {Ms(renderMs)}\nWait  {wait} ms    Cams  {cameras}\n" +
            $"URP scale  {ScaleText}\nTriangles  {tri}\nDraw  {dc}    SetPass  {sp}\nRAM  {ram} MiB";
        if (recording)
        {
            if (mainMs > 0) { mainSum += mainMs; mainN++; }
            if (renderMs > 0) { renderSum += renderMs; renderN++; }
            if (gpuMs > 0) { gpuSum += gpuMs; gpuN++; }
            csv.AppendLine(string.Join(",", N(total.Seconds), quality, N(fps), N(total.Fps), low,
                N(1000 / fps), cpu, gpu, tri, dc, sp, ram, N(window.WorstMs), window.Frames.ToString(Inv),
                ScaleText, cameras.ToString(Inv), Ms(mainMs), Ms(renderMs), wait, Configuration()));
            status.text = "REC   " + N(total.Seconds) + " / 60 s    " + Mode;
        }
        else if (notice != null && Time.realtimeSinceStartupAsDouble >= noticeUntil)
        {
            status.text = "LIVE   /   START a new run";
            notice = null;
        }
        window.Clear();
    }

    void StartOrStop()
    {
        if (recording) { Finish("manual"); return; }
        csv = new StringBuilder(24576);
        csv.AppendLine("elapsed_s,quality,fps,avg_fps,low_1pct_fps,frame_ms,cpu_ms,gpu_ms,triangles,draw_calls,setpass,ram_mib,worst_frame_ms,frames,urp_scale,cameras,main_ms,render_ms,present_wait_ms,disabled");
        ResetSample();
        recording = true;
        tools.gameObject.SetActive(false);
        PaintTools();
        action.text = "STOP + SAVE";
        status.text = "REC   0 / 60 s";
    }

    void Finish(string reason)
    {
        Refresh();
        recording = false;
        PaintTools();
        action.text = "START 60s";
        if (total.Frames == 0) { status.text = "No frames captured"; return; }
        string low = total.Frames >= 100 ? N(total.Low()) : "N/A";
        lastSummary = $"{SystemInfo.deviceModel} | {Application.version} | {Screen.width}x{Screen.height} | " +
            $"{Mode} | {N(total.Seconds)}s ({reason}) | Avg {N(total.Fps)} FPS | 1% low {low} | Worst {N(total.WorstMs)} ms" +
            $" | URP {ScaleText} | Cams {Camera.allCamerasCount} | OFF {Configuration()}" +
            $" | Sample means (ms) Main {Ms(mainSum / Math.Max(1, mainN))} Render {Ms(renderSum / Math.Max(1, renderN))} GPU {Ms(gpuSum / Math.Max(1, gpuN))}";
        string file = "FPS_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", Inv) + ".csv";
        try
        {
            string folder = Path.Combine(Application.persistentDataPath, "Performance");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, file);
            File.WriteAllText(path, csv.ToString(), Encoding.UTF8);
            Debug.Log("Journey performance: " + lastSummary + "\n" + path);
            status.text = $"Saved   Avg {N(total.Fps)}   Low {low}";
        }
        catch (Exception e)
        {
            status.text = "Save failed   /   COPY summary";
            Debug.LogWarning("Journey performance: " + e.Message);
        }
        csv = null;
        ResetLive();
    }

    void ResetLive()
    {
        notice = status.text;
        noticeUntil = Time.realtimeSinceStartupAsDouble + 12;
        total.Clear();
        window.Clear();
        firstProfile = graphics.ProfileName;
        mixed = false;
        skipFrame = true;
    }

    void Copy()
    {
        if (recording) return;
        if (lastSummary != null) GUIUtility.systemCopyBuffer = lastSummary;
        status.text = lastSummary == null ? "Run a test first" : "Last summary copied";
        notice = status.text;
        noticeUntil = Time.realtimeSinceStartupAsDouble + 4;
    }

    static RectTransform Box(string label, Transform parent, float x, float y, float w, float h)
    {
        var rt = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    Text Label(RectTransform box, int size)
    {
        var text = box.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        text.supportRichText = false;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 13;
        text.resizeTextMaxSize = size;
        return text;
    }

    Text ButtonAt(string caption, float x, float width, UnityEngine.Events.UnityAction click, float y = 346, RectTransform parent = null, float height = 52)
    {
        var rt = Box(caption, parent ? parent : panel, x, y, width, height);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = new Color(.06f, .39f, .43f, 1);
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(click);
        var label = Label(Box("Label", rt, 4, 0, width - 8, height), 19);
        label.alignment = TextAnchor.MiddleCenter;
        label.text = caption;
        return label;
    }

    void Build()
    {
        total = new FrameStats();
        window = new FrameStats();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("Journey diagnostics", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        overlay = root.GetComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 32760;
        panel = Box("Monitor", root.transform, 0, 0, 344, 473);
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(.01f, .04f, .08f, .84f);
        bg.raycastTarget = false;
        title = Label(Box("FPS", panel, 14, 7, 316, 39), 27);
        details = Label(Box("Metrics", panel, 14, 46, 316, 253), 22);
        status = Label(Box("Run", panel, 14, 302, 316, 36), 18);
        status.color = new Color(.62f, .94f, 1);
        action = ButtonAt("START 60s", 12, 148, StartOrStop);
        ButtonAt("COPY", 168, 99, Copy);
        ButtonAt("X", 275, 57, Hide);
        BuildTools();
    }

    // Player options outlive the diagnostics overlay. Always undo diagnostic changes first.
    static JourneyPerformanceMonitor playerOwner;
    readonly Dictionary<Test, List<Action>> playerOff = new Dictionary<Test, List<Action>>();
    readonly Dictionary<Test, Button> playerButtons = new Dictionary<Test, Button>();
    RectTransform advanced;
    Button template, resolution;
    readonly float[] playerScales = { 0, .4f, .5f, .65f, .8f, 1f };
    int customScale;
    float baseScale;
    UniversalRenderPipelineAsset customAsset;

    void SetPlayerScale()
    {
        if (customAsset) customAsset.renderScale = baseScale;
        customAsset = null;
        if (customScale == 0 || !Pipeline) return;
        customAsset = Pipeline;
        baseScale = customAsset.renderScale;
        customAsset.renderScale = playerScales[customScale];
    }
    string PlayerKey => "JourneyOfLight.Graphics.Off.v1." + graphics.Profile;
    int preference;
    static int Bit(Test t) => 1 << (int)t;
    static readonly Test[] Options = { Test.MiniMap, Test.Animals, Test.Trees, Test.Grass,
        Test.Bushes, Test.Shadows, Test.PostFX, Test.Particles };

    static void Place(Button b, float x, float y, float w, float h)
    {
        var rect = (RectTransform)b.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(w, h);
        rect.localScale = Vector3.one;
    }

    static void Caption(Button b, string fa, string en, string ar)
    {
        var text = b.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (!text) return;
        var tr = text.GetComponent<JourneyLocalizedText>();
        if (!tr) tr = text.gameObject.AddComponent<JourneyLocalizedText>();
        tr.target = text;
        tr.persian = fa;
        tr.english = en;
        tr.arabic = ar;
        tr.Refresh();
        text.enableAutoSizing = true;
        text.fontSizeMin = 16;
        text.fontSizeMax = 35;
    }

    Button CloneControl(Transform parent, string id, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction clicked)
    {
        var b = Instantiate(template, parent, false);
        b.name = id;
        b.onClick = new Button.ButtonClickedEvent();
        if (clicked != null) b.onClick.AddListener(clicked);
        b.interactable = true;
        Place(b, x, y, w, h);
        b.gameObject.SetActive(true);
        return b;
    }

    internal Button CreateQualityControls(JourneyGraphicsSettings settings, Button high, Button low, Button veryLow)
    {
        graphics = settings;
        template = low;
        Transform group = low.transform.parent;
        if (!veryLow)
            foreach (var b in group.GetComponentsInChildren<Button>(true))
                if (b.name.Replace(" ", "").Equals("VeryLowQuality", StringComparison.OrdinalIgnoreCase))
                { veryLow = b; break; }
        if (!veryLow) veryLow = CloneControl(group, "Very Low Quality", 0, -133, 365, 121, null);
        Place(high, 0, 142, 365, 121);
        Place(low, 0, 4, 365, 121);
        Place(veryLow, 0, -134, 365, 121);
        veryLow.gameObject.SetActive(true);
        Caption(veryLow, "کیفیت خیلی پایین", "Very Low Quality", "جودة منخفضة جدا");
        var open = CloneControl(group, "Advanced Graphics", 0, -281, 425, 121, () => {
            if (visible) Hide();
            advanced.SetAsLastSibling();
            advanced.gameObject.SetActive(true);
            PaintPlayer();
        });
        Caption(open, "تنظیمات تخصصی", "Advanced Settings", "إعدادات متقدمة");

        // Attached to page two so existing page navigation and menu visibility still apply.
        advanced = new GameObject("Advanced Graphics Panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        advanced.SetParent(group.parent, false);
        advanced.anchorMin = Vector2.zero;
        advanced.anchorMax = Vector2.one;
        advanced.offsetMin = advanced.offsetMax = Vector2.zero;
        advanced.GetComponent<Image>().color = new Color(.015f, .07f, .12f, .97f);
        advanced.gameObject.SetActive(false);
        var content = Box("Settings", advanced, 0, 0, 1120, 820);
        content.anchorMin = content.anchorMax = content.pivot = Vector2.one * .5f;
        content.anchoredPosition = Vector2.zero;
        int i = 0;
        foreach (var item in Options)
        {
            Test key = item;
            playerButtons[key] = CloneControl(content, "Option " + item, i % 2 == 0 ? 264 : -264,
                212 - (i / 2) * 131, 490, 113, () => FlipPlayer(key));
            i++;
        }
        resolution = CloneControl(content, "Render scale", 0, 340, 610, 100, () => {
            BeforeQualityChange();
            customScale = (customScale + 1) % playerScales.Length;
            SetPlayerScale();
            PlayerPrefs.SetInt(PlayerKey + ".Scale", customScale);
            PlayerPrefs.Save();
            PaintPlayer();
        });
        var reset = CloneControl(content, "Restore profile", 264, -330, 490, 120, () => {
            PlayerPrefs.DeleteKey(PlayerKey);
            PlayerPrefs.DeleteKey(PlayerKey + ".Scale");
            PlayerPrefs.Save();
            BeforeQualityChange();
            ReleasePlayerOptions();
            ApplyPlayerOptions(graphics);
        });
        Caption(reset, "بازنشانی این کیفیت", "Reset this profile", "إعادة ضبط الجودة");
        var back = CloneControl(content, "Close advanced", -264, -330, 490, 120,
            () => advanced.gameObject.SetActive(false));
        Caption(back, "بازگشت", "Back", "رجوع");
        return veryLow;
    }

    void PaintPlayer()
    {
        if (!advanced || !graphics || !resolution) return;
        Caption(resolution, "مقیاس رندر " + ScaleText + (customScale == 0 ? " (پیش‌فرض)" : ""),
            "Render scale " + ScaleText + (customScale == 0 ? " (Default)" : ""),
            "دقة العرض " + ScaleText + (customScale == 0 ? " (افتراضي)" : ""));
        Rect area = advanced.rect;
        if (area.width > 0 && area.height > 0)
            advanced.GetChild(0).localScale = Vector3.one * Mathf.Min(area.width / 1150f, area.height / 850f);
        string[] fa = { "نقشه", "حیوانات (این اجرا)", "درخت‌ها", "علف‌ها", "بوته‌ها", "سایه‌ها", "جلوه‌های تصویر", "ذرات" };
        string[] ar = { "الخريطة", "الحيوانات (مؤقت)", "الأشجار", "العشب", "الشجيرات", "الظلال", "مؤثرات الصورة", "الجسيمات" };
        for (int i = 0; i < Options.Length; ++i)
        {
            var key = Options[i];
            Button b = playerButtons[key];
            bool locked = key == Test.Trees && graphics.Profile == 2;
            bool off = locked || (preference & Bit(key)) != 0;
            b.interactable = !locked;
            Caption(b, fa[i] + (off ? "  |  خاموش" : "  |  پیش‌فرض"),
                (key == Test.Animals ? "Animals (session)" : key.ToString()) + (off ? "  |  Off" : "  |  Default"),
                ar[i] + (off ? "  |  إيقاف" : "  |  افتراضي"));
            if (b.targetGraphic) b.targetGraphic.color = off ? new Color(1f,.68f,.48f) : Color.white;
        }
    }

    void FlipPlayer(Test key)
    {
        if (key == Test.Trees && graphics.Profile == 2) return;
        BeforeQualityChange();
        bool requested = (preference & Bit(key)) == 0;
        if (requested) preference |= Bit(key); else preference &= ~Bit(key);
        ApplyOption(key, requested);
        // A new session must never begin with animal quests suspended.
        PlayerPrefs.SetInt(PlayerKey, preference & ~Bit(Test.Animals));
        PlayerPrefs.Save();
        PaintPlayer();
    }

    void ApplyOption(Test key, bool disable)
    {
        if (playerOff.TryGetValue(key, out var old))
        {
            if (disable) return;
            playerOff.Remove(key);
            UndoChanges(old);
        }
        if (!disable) return;
        var list = new List<Action>();
        try
        {
            DisableFeature(key, list, true);
            playerOff.Add(key, list);
        }
        catch (Exception ex)
        {
            UndoChanges(list);
            preference &= ~Bit(key);
            Debug.LogException(ex);
        }
    }

    internal void ApplyPlayerOptions(JourneyGraphicsSettings settings)
    {
        graphics = settings;
        playerOwner = this;
        customScale = Mathf.Clamp(PlayerPrefs.GetInt(PlayerKey + ".Scale", 0), 0, playerScales.Length - 1);
        SetPlayerScale();
        preference = PlayerPrefs.GetInt(PlayerKey, 0) & ~Bit(Test.Animals);
        foreach (var key in Options)
            if ((preference & Bit(key)) != 0 || (key == Test.Trees && graphics.Profile == 2))
                ApplyOption(key, true);
        PaintPlayer();
    }

    internal void ReleasePlayerOptions()
    {
        if (customAsset) customAsset.renderScale = baseScale;
        customAsset = null;
        if (playerOwner == this) playerOwner = null;
        foreach (var item in playerOff) UndoChanges(item.Value);
        playerOff.Clear();
    }

    // Overrides live only while this monitor is visible. No changes to PlayerPrefs or TerrainData.
    enum Test { Terrain, Trees, Grass, Bushes, Water, MiniMap, Shadows, PostFX, Enemies, Animals, Particles, Cameras }
    static JourneyPerformanceMonitor owner;
    internal static bool EnemiesPaused => owner && owner.changes.ContainsKey(Test.Enemies);
    internal static bool AnimalsPaused => (owner && owner.changes.ContainsKey(Test.Animals)) ||
        (playerOwner && playerOwner.playerOff.ContainsKey(Test.Animals));
    readonly Dictionary<Test, List<Action>> changes = new Dictionary<Test, List<Action>>();
    readonly Dictionary<Test, Text> switches = new Dictionary<Test, Text>();
    readonly float[] scales = { .5f, .65f, .8f, 1f };
    readonly Text[] presets = new Text[4];
    RectTransform tools;
    Text lab, caption;
    UniversalRenderPipelineAsset scaledAsset;
    float savedScale;
    double mainSum, renderSum, gpuSum;
    int mainN, renderN, gpuN;

    static UniversalRenderPipelineAsset Pipeline =>
        GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
    static string ScaleText => Pipeline ? Pipeline.renderScale.ToString("0.00", Inv) : "N/A";
    string Configuration()
    {
        var result = new StringBuilder();
        foreach (var pair in switches)
            if (changes.ContainsKey(pair.Key) || playerOff.ContainsKey(pair.Key))
            {
                if (result.Length > 0) result.Append('+');
                result.Append(pair.Key);
            }
        return result.Length == 0 ? "none" : result.ToString();
    }

    void BuildTools()
    {
        lab = ButtonAt("TESTS", 12, 320, () => {
            tools.gameObject.SetActive(!tools.gameObject.activeSelf);
            PaintTools();
        }, 407);
        tools = Box("Isolation tests", panel, 355, 0, 388, 473);
        var background = tools.gameObject.AddComponent<Image>();
        background.color = new Color(.01f, .04f, .08f, .94f);
        background.raycastTarget = false;
        caption = Label(Box("Heading", tools, 12, 4, 364, 36), 18);
        for (int i = 0; i < scales.Length; i++)
        {
            float value = scales[i];
            presets[i] = ButtonAt(value.ToString("0.00", Inv), 12 + i * 93, 85, () => SetScale(value), 43, tools, 44);
        }
        foreach (Test item in Enum.GetValues(typeof(Test)))
        {
            Test key = item;
            int n = (int)item;
            switches[key] = ButtonAt(key.ToString(), 12 + n % 2 * 186, 178,
                () => ToggleTest(key), 97 + n / 2 * 52, tools, 46);
        }
        ButtonAt("RESET ALL", 12, 364, () => {
            if (recording) Finish("reset");
            RestoreTests();
            BeginLive("Defaults restored");
        }, 412, tools, 48);
        tools.gameObject.SetActive(false);
    }

    static void Mark(Text text, bool active)
    {
        text.transform.parent.GetComponent<Image>().color = active ?
            new Color(.68f, .22f, .09f) : new Color(.06f, .39f, .43f);
    }

    void PaintTools()
    {
        if (!tools) return;
        lab.text = (tools.gameObject.activeSelf ? "FOLD" : "TESTS") + "   /   " + changes.Count + " OFF" +
            (scaledAsset ? "   Scale " + ScaleText : "");
        caption.text = recording ? "Recording  /  STOP before changing" : "URP scale " + ScaleText + "   /   Tap to disable";
        for (int i = 0; i < scales.Length; i++)
            Mark(presets[i], Pipeline && Mathf.Approximately(scales[i], Pipeline.renderScale));
        foreach (var pair in switches)
        {
            bool off = changes.ContainsKey(pair.Key) || playerOff.ContainsKey(pair.Key);
            string name = pair.Key == Test.Cameras ? "Extra cams" : pair.Key.ToString();
            pair.Value.text = name + (off ? " OFF" : "");
            Mark(pair.Value, off);
        }
    }

    void BeginLive(string message)
    {
        ResetSample();
        status.text = message;
        PaintTools();
    }

    void SetScale(float value)
    {
        if (recording) return;
        var asset = Pipeline;
        if (!asset) { status.text = "No active URP asset"; return; }
        if (scaledAsset != asset)
        {
            if (scaledAsset) scaledAsset.renderScale = savedScale;
            scaledAsset = asset;
            savedScale = asset.renderScale;
        }
        asset.renderScale = value;
        BeginLive("URP scale   " + ScaleText);
    }

    static void UndoChanges(List<Action> list)
    {
        for (int i = list.Count - 1; i >= 0; i--)
            try { list[i](); } catch (Exception error) { Debug.LogException(error); }
    }

    void ToggleTest(Test key)
    {
        if (recording) return;
        if (playerOff.ContainsKey(key)) { status.text = key + " already off in settings"; return; }
        if (changes.TryGetValue(key, out var list))
        {
            changes.Remove(key);
            UndoChanges(list);
            BeginLive(key + " restored");
            return;
        }
        list = new List<Action>();
        try
        {
            DisableFeature(key, list);
            if (list.Count == 0) { status.text = key + "  /  no active targets"; return; }
            changes.Add(key, list);
            BeginLive(key + " OFF");
        }
        catch (Exception error)
        {
            changes.Remove(key);
            UndoChanges(list);
            Debug.LogException(error);
            status.text = "Test unavailable";
        }
    }

    void RestoreTests()
    {
        foreach (var entry in changes) UndoChanges(entry.Value);
        changes.Clear();
        if (scaledAsset) scaledAsset.renderScale = savedScale;
        scaledAsset = null;
        PaintTools();
    }

    internal void BeforeQualityChange()
    {
        if (!visible) return;
        if (recording) Finish("quality change");
        RestoreTests();
        BeginLive("Quality changed / tests reset");
    }

    T[] Targets<T>(bool player) where T : Component => FindObjectsByType<T>(
        player ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None);

    T[] All<T>() where T : Component => FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

    static bool Matches(Transform t, Test key)
    {
        for (; t; t = t.parent)
        {
            var n = t.name.ToLowerInvariant();
            switch (key)
            {
                case Test.Trees:
                    if (n.StartsWith("tree_") || n.StartsWith("birch_") || n.StartsWith("spruce_") ||
                        n.StartsWith("p_ffe_tree_") || n.StartsWith("p_ffe_birch_") ||
                        n.StartsWith("p_ffe_spruce_") || n.StartsWith("palm_")) return true;
                    break;
                case Test.Bushes:
                    if (n.StartsWith("bush") || n.StartsWith("p_ffe_bush") || n.StartsWith("sm_env_bush")) return true;
                    break;
                case Test.Grass:
                    if (n.StartsWith("grass_") || n.StartsWith("p_ffe_grass")) return true;
                    break;
                case Test.Water:
                    if (n.StartsWith("water plane") || n.StartsWith("water_plane") ||
                        n.StartsWith("p_ffe_waterfall") || n == "ocean") return true;
                    break;
            }
        }
        return false;
    }

    static void Suppress(Renderer r, List<Action> undo)
    {
        if (!r || r.forceRenderingOff) return;
        undo.Add(() => { if (r) r.forceRenderingOff = false; });
        r.forceRenderingOff = true;
    }

    void DisableFeature(Test key, List<Action> undo, bool player = false)
    {
        switch (key)
        {
            case Test.Terrain:
            case Test.Grass:
            case Test.Trees:
            case Test.Bushes:
            case Test.Water:
                foreach (var t in Targets<Terrain>(player))
                {
                    if (!player && !t.enabled) continue;
                    if (key == Test.Terrain && t.drawHeightmap)
                    {
                        undo.Add(() => { if (t) t.drawHeightmap = true; });
                        t.drawHeightmap = false;
                    }
                    if (key == Test.Trees && t.treeDistance > 0)
                    {
                        float d = t.treeDistance;
                        undo.Add(() => { if (t) t.treeDistance = d; });
                        t.treeDistance = 0;
                    }
                    if (key == Test.Grass && t.detailObjectDistance > 0)
                    {
                        float d = t.detailObjectDistance;
                        undo.Add(() => { if (t) t.detailObjectDistance = d; });
                        t.detailObjectDistance = 0;
                    }
                }
                if (key != Test.Terrain)
                    foreach (var r in Targets<MeshRenderer>(player))
                        if (Matches(r.transform, key)) Suppress(r, undo);
                break;
            case Test.MiniMap:
                foreach (var map in Targets<JourneyMinimap>(player))
                {
                    if (!map.enabled) continue;
                    var root = map.rootUI;
                    bool shown = root && root.activeSelf;
                    undo.Add(() => {
                        if (map) map.enabled = true;
                        if (root) root.SetActive(shown);
                    });
                    map.enabled = false;
                }
                break;
            case Test.Shadows:
                var pipeline = Pipeline;
                if (pipeline && pipeline.shadowDistance > 0)
                {
                    float previous = pipeline.shadowDistance;
                    undo.Add(() => { if (pipeline) pipeline.shadowDistance = previous; });
                    pipeline.shadowDistance = 0;
                }
                foreach (var light in All<Light>())
                {
                    if (!light.enabled || light.shadows == LightShadows.None) continue;
                    var shadow = light.shadows;
                    undo.Add(() => { if (light) light.shadows = shadow; });
                    light.shadows = LightShadows.None;
                }
                break;
            case Test.PostFX:
                foreach (var data in Targets<UniversalAdditionalCameraData>(player))
                {
                    if (!data.renderPostProcessing) continue;
                    undo.Add(() => { if (data) data.renderPostProcessing = true; });
                    data.renderPostProcessing = false;
                }
                break;
            case Test.Cameras:
                var main = Camera.main;
                if (!main || !main.isActiveAndEnabled || main.targetTexture) break;
                foreach (var cam in Camera.allCameras)
                {
                    if (cam == main || cam.CompareTag("MainCamera") || cam.cameraType != CameraType.Game) continue;
                    if (cam.TryGetComponent<UniversalAdditionalCameraData>(out var extra) &&
                        extra.renderType == CameraRenderType.Overlay) continue;
                    if (!cam.targetTexture && (cam.cullingMask & ~(1 << 5)) == 0) continue;
                    undo.Add(() => { if (cam) cam.enabled = true; });
                    cam.enabled = false;
                }
                break;
            case Test.Particles:
                foreach (var p in All<ParticleSystem>())
                {
                    Suppress(p.GetComponent<ParticleSystemRenderer>(), undo);
                    if (!p.isPlaying) continue;
                    undo.Add(() => { if (p && p.isPaused && p.gameObject.activeInHierarchy) p.Play(false); });
                    p.Pause(false);
                }
                break;
            case Test.Enemies:
            case Test.Animals:
                PauseActors(key, undo);
                break;
        }
    }

    void PauseActors(Test key, List<Action> undo)
    {
        // Gate gameplay ticks rather than calling destructive OnDisable handlers.
        var animated = new HashSet<Animator>();
        var actors = new List<MonoBehaviour>();
        if (key == Test.Enemies)
        {
            foreach (var e in All<JourneySkeletonEnemy>()) { actors.Add(e); animated.Add(e.modelAnimator); }
            foreach (var e in All<JourneyRiderGuard>()) { actors.Add(e); animated.Add(e.animator); }
            actors.AddRange(All<JourneyEmberwing>());
        }
        else
        {
            foreach (var a in All<JourneyBearGuide>()) { actors.Add(a); animated.Add(a.bearAnimator); }
            foreach (var a in All<JourneyRabbitGuide>()) { actors.Add(a); animated.Add(a.rabbitAnimator); }
            actors.AddRange(All<JourneyMooseGuide>());
            actors.AddRange(All<JourneyApiary>());
            actors.AddRange(All<JourneyReef>());
        }
        if (actors.Count == 0) return;
        undo.Add(() => { }); // The switch itself guards Update/LateUpdate, even without an Animator.
        foreach (var actor in actors)
        {
            if (actor is JourneyApiary || actor is JourneyReef) continue;
            foreach (var a in actor.GetComponentsInChildren<Animator>()) animated.Add(a);
            var agent = actor.GetComponent<NavMeshAgent>();
            if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isStopped)
            {
                undo.Add(() => { if (agent && agent.isActiveAndEnabled && agent.isOnNavMesh) agent.isStopped = false; });
                agent.isStopped = true;
            }
        }
        foreach (var a in animated)
        {
            if (!a || !a.isActiveAndEnabled) continue;
            bool keep = a.keepAnimatorStateOnDisable;
            undo.Add(() => { if (a) { a.enabled = true; a.keepAnimatorStateOnDisable = keep; } });
            a.keepAnimatorStateOnDisable = true;
            a.enabled = false;
        }
    }

    void Layout()
    {
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        safe = Screen.safeArea;
        float scale = Mathf.Min(safe.width / 960f, safe.height / 760f);
        panel.localScale = Vector3.one * scale;
        panel.anchoredPosition = new Vector2(safe.xMin + 12 * scale,
            safe.yMax - lastHeight - 142 * scale);
    }
}
