using System;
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
    bool visible, recording, skipFrame, firstMedium, mixed;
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

    void Start() => FindStars();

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
            if (visible) Hide(); else Show();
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
        mixed |= firstMedium != graphics.IsMediumMode;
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
        visible = true;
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
        firstMedium = graphics.IsMediumMode;
        skipFrame = true;
        title.text = "FPS   ...";
        title.color = Color.white;
        details.text = "Sampling...";
        notice = null;
    }

    void Hide()
    {
        if (!visible) return;
        if (recording) Finish("hidden");
        visible = false;
        if (overlay) overlay.gameObject.SetActive(false);
        triangles.Dispose();
        draws.Dispose();
        passes.Dispose();
        memory.Dispose();
    }

    void OnDisable() => Hide();
    void OnDestroy() { if (overlay) Destroy(overlay.gameObject); }
    void OnApplicationPause(bool paused)
    {
        if (paused && recording) Finish("paused");
        skipFrame = true;
        taps = 0;
    }

    string Mode => mixed ? "Mixed" : firstMedium ? "Medium" : "High";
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
        string tri = Count(Read(triangles)), dc = Count(Read(draws)), sp = Count(Read(passes));
        long bytes = Read(memory);
        string ram = bytes > 0 ? N(bytes / 1048576.0) : "N/A";
        string quality = graphics.IsMediumMode ? "Medium" : "High";
        title.text = "FPS  " + N(fps) + "     /     " + quality;
        title.color = fps >= 50 ? new Color(.4f, 1, .6f) : fps >= 30 ? Color.yellow :
            fps >= 20 ? new Color(1, .58f, .15f) : new Color(1, .32f, .32f);
        details.text = $"Avg  {N(total.Fps)}      1% low  {low}\nFrame  {N(1000 / fps)} ms\n" +
            $"CPU  {cpu}    GPU  {gpu} ms\nTriangles  {tri}\nDraw  {dc}    SetPass  {sp}\nRAM  {ram} MiB";
        if (recording)
        {
            csv.AppendLine(string.Join(",", N(total.Seconds), quality, N(fps), N(total.Fps), low,
                N(1000 / fps), cpu, gpu, tri, dc, sp, ram, N(window.WorstMs), window.Frames.ToString(Inv)));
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
        csv.AppendLine("elapsed_s,quality,fps,avg_fps,low_1pct_fps,frame_ms,cpu_ms,gpu_ms,triangles,draw_calls,setpass,ram_mib,worst_frame_ms,frames");
        ResetSample();
        recording = true;
        action.text = "STOP + SAVE";
        status.text = "REC   0 / 60 s";
    }

    void Finish(string reason)
    {
        Refresh();
        recording = false;
        action.text = "START 60s";
        if (total.Frames == 0) { status.text = "No frames captured"; return; }
        string low = total.Frames >= 100 ? N(total.Low()) : "N/A";
        lastSummary = $"{SystemInfo.deviceModel} | {Application.version} | {Screen.width}x{Screen.height} | " +
            $"{Mode} | {N(total.Seconds)}s ({reason}) | Avg {N(total.Fps)} FPS | 1% low {low} | Worst {N(total.WorstMs)} ms";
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
        firstMedium = graphics.IsMediumMode;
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

    Text ButtonAt(string caption, float x, float width, UnityEngine.Events.UnityAction click)
    {
        var rt = Box(caption, panel, x, 269, width, 52);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = new Color(.06f, .39f, .43f, 1);
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(click);
        var label = Label(Box("Label", rt, 4, 0, width - 8, 52), 19);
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
        panel = Box("Monitor", root.transform, 0, 0, 344, 335);
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(.01f, .04f, .08f, .84f);
        bg.raycastTarget = false;
        title = Label(Box("FPS", panel, 14, 7, 316, 39), 27);
        details = Label(Box("Metrics", panel, 14, 46, 316, 177), 22);
        status = Label(Box("Run", panel, 14, 225, 316, 36), 18);
        status.color = new Color(.62f, .94f, 1);
        action = ButtonAt("START 60s", 12, 148, StartOrStop);
        ButtonAt("COPY", 168, 99, Copy);
        ButtonAt("X", 275, 57, Hide);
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
