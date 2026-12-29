using System;
using System.Collections;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class JourneyQuranReader : MonoBehaviour
{
    [Serializable] private struct Chapter { public int number, verses, dataOffset; public string title; }
    [Serializable] private struct Card
    {
        public Button button;
        public TMP_Text text, percent, status;
        public Image stars;
    }

    [SerializeField, Min(0f)] private float interactionDistance = 10f;
    // Shared by the four readers and four shrines, so no scene-wide lookup
    // is repeated per frame or separately for every decorative object.
    public const float AnimationDistance = 70f;
    private static Character distancePlayer;
    private static float nextPlayerLookup;
    [SerializeField] private float degreesPerSecond = 15f;
    [SerializeField] private GameObject panel, chapterPage, versePage;
    [SerializeField] private Button back, previous, next;
    [SerializeField] private TMP_Text title;
    [SerializeField] private Card[] chapters, verses;
    [SerializeField] private Chapter[] catalog;
    [SerializeField] private Sprite[] starsByCount = new Sprite[6];
    [SerializeField] private QuranJsonRepository repository;
    [SerializeField] private JourneyVerseVoicePanel voice;
    [Header("Surah Progress")]
    [SerializeField] private Sprite starIcon;
    [SerializeField] private Sprite lockIcon;
    [Header("Reader Feedback")]
    [SerializeField] private AudioClip quranOpenSound;
    [Tooltip("Back, previous, next and opening an unlocked surah.")]
    [SerializeField] private AudioClip navigationSound;
    [SerializeField] private bool showRecordingAnimation = true;
    private RawImage recordingImage;
    private Image hiddenStars;
    private Graphic recordingBackground;
    [SerializeField, Range(1f, 1.8f)] private float recordingBrightness = 1.45f;
    private Material originalBackground, brightBackground;
    private RectTransform recordingText;
    private Vector2 originalTextMin;
    private int recordingSlot = -1;
    private float recordingStart;
    private int lastFrame;
    [SerializeField, Range(0f, 1f)] private float tapVolume = 0.8f;
    [SerializeField] private bool lightHaptic = true;
    [Header("Reader Performance")]
    [SerializeField] private bool reduceBackgroundLoad = true;
    private static JourneyQuranReader activeReader;
    public static bool IsOpen => activeReader != null;
    public static bool WorldSuspended => IsOpen && activeReader.suspended;
    private AudioSource tapSource;
    private Camera worldCamera;
    private CameraClearFlags savedClearFlags;
    private int savedMask, savedFrameRate;
    private float savedTimeScale;
    private bool suspended, cappedFrameRate;

    private const int MaxStars = 5;
    private const string ScorePrefix = "JourneyOfLight.QuranReader.Best.v1.";
    private TMP_Text progressText;
    private Image progressStar;
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private Coroutine[] scoreRestores;
    private int chapter = -1, page, chapterListPage, selected = -1;

    // All world copies share one panel. Only the open book owns its callbacks.
    private readonly List<(Button button, UnityAction action)> bindings = new List<(Button, UnityAction)>();

    private void Bind(Button button, UnityAction action)
    {
        bindings.Add((button, action));
        button.onClick.AddListener(action);
    }

    private void BindPanel()
    {
        scoreRestores = new Coroutine[verses.Length];
        voice.ScoreEvaluated += Scored;
        Bind(back, Back);
        Bind(previous, () => Move(-1));
        Bind(next, () => Move(1));
        for (int i = 0; i < chapters.Length; i++)
        {
            int slot = i;
            Bind(chapters[i].button, () => OpenChapter(slot));
        }
        for (int i = 0; i < verses.Length; i++)
        {
            int slot = i;
            Bind(verses[i].button, () => Record(slot));
        }
    }

    private void OnDisable()
    {
        if (activeReader == this) Close();
    }

    private void Feedback(AudioClip clip, bool vibrate = true)
    {
        if (tapSource) tapSource.Stop();
        if (clip && tapVolume > 0f)
        {
            if (!tapSource)
            {
                tapSource = gameObject.AddComponent<AudioSource>();
                tapSource.playOnAwake = false;
                tapSource.spatialBlend = 0f;
                tapSource.ignoreListenerPause = true;
            }
            tapSource.clip = clip;
            tapSource.volume = tapVolume;
            tapSource.Play();
        }
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (vibrate && lightHaptic)
        {
            CandyCoded.HapticFeedback.HapticFeedback.LightFeedback();
        }
#endif
    }

    private void HideRecording()
    {
        if (recordingImage) recordingImage.enabled = false;
        if (hiddenStars) hiddenStars.enabled = hiddenStars.sprite != null;
        if (recordingBackground) recordingBackground.material = originalBackground;
        originalBackground = null;
        if (recordingText) recordingText.anchorMin = originalTextMin;
        recordingBackground = null;
        recordingText = null;
        hiddenStars = null;
        recordingImage = null;
        recordingSlot = -1;
    }

    private void BeginRecordingVisuals(Card card)
    {
        recordingBackground = card.button.targetGraphic;
        if (recordingBackground)
        {
            // UI vertex colors clamp at white. Tint a private material instead, keeping
            // the sliced image, its alpha and the shared UI material unchanged.
            Material source = recordingBackground.material;
            originalBackground = source == recordingBackground.defaultMaterial ? null : source;
            if (source && source.HasProperty("_Color"))
            {
                if (!brightBackground) brightBackground = new Material(source);
                float gain = recordingBrightness;
                brightBackground.SetColor("_Color", source.GetColor("_Color") *
                    new Color(gain, gain * 1.14f, gain * 1.03f, 1f));
                recordingBackground.material = brightBackground;
            }
        }
        if (!showRecordingAnimation || !card.stars) return;
        var sheet = Resources.Load<Texture2D>("JourneyRecordingChick");
        if (!sheet) return;

        hiddenStars = card.stars;
        hiddenStars.enabled = false;
        var root = (RectTransform)card.button.transform;
        var center = new Vector2(.14f, .5f);
        recordingImage = SharedGraphic<RawImage>(root, "Recording Chick", center, center);
        recordingImage.texture = sheet;

        // Scale the previous fit-in-stars size uniformly, keeping the verse clear.
        const float aspect = 192f / 80f;
        Vector2 area = hiddenStars.rectTransform.rect.size;
        float height = 2.5f * Mathf.Min(area.y, area.x / aspect);
        float width = height * aspect;
        float halfWidth = width / (2f * Mathf.Max(1f, root.rect.width));
        center.x = Mathf.Max(center.x, halfWidth + .01f);
        RectTransform rect = recordingImage.rectTransform;
        rect.anchorMin = rect.anchorMax = center;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, height);
        recordingText = card.text.rectTransform;
        originalTextMin = recordingText.anchorMin;
        recordingText.anchorMin = new Vector2(Mathf.Max(originalTextMin.x, center.x + halfWidth + .01f), originalTextMin.y);
        recordingImage.enabled = true;
        recordingStart = Time.unscaledTime;
        lastFrame = -1;
    }

    private void UpdateRecording()
    {
        if (chapter < 0 || selected < 0 || !voice.IsRecording)
        {
            if (recordingSlot >= 0) HideRecording();
            return;
        }
        if (recordingSlot != selected)
        {
            HideRecording();
            recordingSlot = selected;
            BeginRecordingVisuals(verses[selected]);
        }
        if (!recordingImage) return;
        // Four columns, eight rows, top left first. Only update UVs when the frame changes.
        int frame = Mathf.FloorToInt((Time.unscaledTime - recordingStart) * 11f) % 32;
        if (frame == lastFrame) return;
        lastFrame = frame;
        recordingImage.uvRect = new Rect((frame % 4) * .25f, (7 - frame / 4) * .125f, .25f, .125f);
    }

    private void SuspendWorld(Camera cam)
    {
        if (!reduceBackgroundLoad || suspended) return;
        suspended = true;
        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        savedFrameRate = Application.targetFrameRate;
        cappedFrameRate = Application.isMobilePlatform && (savedFrameRate <= 0 || savedFrameRate > 30);
        if (cappedFrameRate) Application.targetFrameRate = 30;

        // Keep Camera.main and its AudioListener available to gameplay services.
        var canvas = panel.GetComponentInParent<Canvas>(true);
        if (!canvas || canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;
        worldCamera = cam;
        savedMask = cam.cullingMask;
        savedClearFlags = cam.clearFlags;
        cam.cullingMask = 0;
        cam.clearFlags = CameraClearFlags.SolidColor;
    }

    private void ResumeWorld()
    {
        if (!suspended) return;
        if (worldCamera)
        {
            worldCamera.cullingMask = savedMask;
            worldCamera.clearFlags = savedClearFlags;
        }
        worldCamera = null;
        if (cappedFrameRate) Application.targetFrameRate = savedFrameRate;
        Time.timeScale = savedTimeScale;
        suspended = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDistancePlayer()
    {
        distancePlayer = null;
        nextPlayerLookup = 0f;
    }

    public static bool TryGetPlayerPosition(out Vector3 position)
    {
        if (JourneyRideSession.TryGetObserverPosition(out position)) return true;
        if (!distancePlayer || !distancePlayer.gameObject.activeInHierarchy || !distancePlayer.IsPlayer)
        {
            distancePlayer = null;
            if (Time.unscaledTime >= nextPlayerLookup)
            {
                nextPlayerLookup = Time.unscaledTime + .5f;
                foreach (var candidate in FindObjectsByType<Character>(FindObjectsSortMode.None))
                {
                    if (!candidate.gameObject.activeInHierarchy || !candidate.IsPlayer) continue;
                    distancePlayer = candidate;
                    break;
                }
            }
        }
        if (distancePlayer)
        {
            position = distancePlayer.transform.position;
            return true;
        }
        position = default;
        return false;
    }

    public static bool IsWithinAnimationDistance(Vector3 position) =>
        TryGetPlayerPosition(out Vector3 playerPosition) &&
        (playerPosition - position).sqrMagnitude <= AnimationDistance * AnimationDistance;

    private void Update()
    {
        if (IsOpen)
        {
            if (activeReader == this && (!panel || !panel.activeInHierarchy || !voice || !voice.isActiveAndEnabled))
                Close();
            else if (activeReader == this) UpdateRecording();
            return;
        }
        if (!TryGetPlayerPosition(out Vector3 playerPosition)) return;
        float playerDistanceSqr = (playerPosition - transform.position).sqrMagnitude;
        if (playerDistanceSqr <= AnimationDistance * AnimationDistance)
            transform.Rotate(Vector3.up, degreesPerSecond * Time.deltaTime, Space.World);

        // No input/raycast work at a distance where interaction cannot succeed.
        // Keep the original interaction distance independent of animation LOD.
        if (playerDistanceSqr >= interactionDistance * interactionDistance ||
            panel.activeSelf || JourneyChestQuiz.IsBusy || JourneyRadialMenu.IsOpen || JourneyRideSession.IsOccupied) return;
        Vector2 point;
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            if (touch.phase != TouchPhase.Began) return;
            point = touch.position;
        }
        else
        {
            if (!Input.GetMouseButtonDown(0)) return;
            point = Input.mousePosition;
        }
        Camera cam = Camera.main;
        if (!cam || !Physics.Raycast(cam.ScreenPointToRay(point), out var hit) || hit.transform != transform) return;
        if (EventSystem.current)
        {
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            foreach (var ui in hits)
                if (ui.module is GraphicRaycaster && ui.gameObject.GetComponentInParent<Selectable>()) return;
        }
        if (!voice.OpenReader()) return;
        activeReader = this;
        BindPanel();
        chapter = -1;
        page = 0;
        panel.SetActive(true);
        Render();
        SuspendWorld(cam);
        Feedback(quranOpenSound);
    }

    private void Close()
    {
        if (activeReader != this) return;
        activeReader = null;
        CancelScoreRestores();
        HideRecording();
        if (brightBackground) Destroy(brightBackground);
        brightBackground = null;
        ResumeWorld();
        if (tapSource) tapSource.Stop();
        foreach (var binding in bindings)
            if (binding.button) binding.button.onClick.RemoveListener(binding.action);
        bindings.Clear();
        if (voice)
        {
            voice.ScoreEvaluated -= Scored;
            voice.CloseReader();
        }
        if (panel) panel.SetActive(false);
        selected = -1;
    }

    internal static void DesktopBack() { if (activeReader) activeReader.Back(); }
    private void Back()
    {
        if (chapter < 0) Close();
        else
        {
            voice.ReleaseReaderVerse();
            chapter = -1;
            page = chapterListPage;
            Render();
        }
        // Play after Close stops the old clip, or after the microphone is released.
        Feedback(navigationSound, false);
    }

    private void OpenChapter(int slot)
    {
        int index = page * chapters.Length + slot;
        if (chapter >= 0 || index < 0 || index >= catalog.Length || index > LastUnlocked()) return;
        chapterListPage = page;
        chapter = index;
        page = 0;
        Render();
        Feedback(navigationSound, false);
    }

    private void Move(int delta)
    {
        if (chapter >= 0) voice.ReleaseReaderVerse();
        page += delta;
        Render();
        Feedback(navigationSound, false);
    }

    private int VerseNumber(int slot) => page * verses.Length + slot + 1;
    private static string ScoreKey(Chapter surah, int verse) => ScorePrefix + surah.number + "." + verse;
    private static int Stars(float score) => Mathf.Clamp(Mathf.RoundToInt(score / 20f), 0, MaxStars);
    private static int Required(Chapter surah) => (MaxStars - 1) * surah.verses;

    private static int Earned(Chapter surah)
    {
        int total = 0;
        for (int verse = 1; verse <= surah.verses; verse++)
            total += Stars(PlayerPrefs.GetFloat(ScoreKey(surah, verse), 0f));
        return total;
    }

    // The first surah is already unlocked. Completing surahs 1 and 2
    // using the existing score threshold unlocks surahs 2 and 3.
    // Once two previously locked surahs are available, the map can move on.
    private const int QuestRequiredNewUnlocks = 2;
    public bool QuestBookComplete => catalog != null &&
        catalog.Length > QuestRequiredNewUnlocks &&
        LastUnlocked() >= QuestRequiredNewUnlocks;

    private int LastUnlocked()
    {
        int index = 0;
        while (index + 1 < catalog.Length && Earned(catalog[index]) >= Required(catalog[index]))
            index++;
        return index;
    }

    // The four readers reuse the same scene cards and header.
    private static T SharedGraphic<T>(Transform parent, string name, Vector2 min, Vector2 max) where T : Graphic
    {
        Transform existing = parent.Find(name);
        if (existing) return existing.GetComponent<T>();
        var child = new GameObject(name, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        var rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var graphic = child.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    private void ShowChapter(Card card, int index, bool locked)
    {
        card.button.interactable = !locked;
        var icon = SharedGraphic<Image>(card.button.transform, "Surah Lock",
            new Vector2(.025f, .29f), new Vector2(.165f, .71f));
        icon.sprite = lockIcon;
        icon.preserveAspect = true;
        icon.enabled = locked && lockIcon != null;
        var rect = card.text.rectTransform;
        rect.anchorMin = new Vector2(icon.enabled ? .18f : .02f, rect.anchorMin.y);
        JourneyLocalizedText.Write(card.text, catalog[index].title, true);
    }

    private void ShowProgress()
    {
        if (!progressText)
        {
            progressText = SharedGraphic<TextMeshProUGUI>(versePage.transform, "Surah Star Count",
                new Vector2(.77f, .905f), new Vector2(.93f, .985f));
            progressText.alignment = TextAlignmentOptions.Center;
            progressText.enableAutoSizing = true;
            progressText.fontSizeMin = 14;
            progressText.fontSizeMax = 40;
            progressStar = SharedGraphic<Image>(versePage.transform, "Surah Star",
                new Vector2(.93f, .91f), new Vector2(.98f, .98f));
            progressStar.preserveAspect = true;
        }
        progressStar.sprite = starIcon;
        progressStar.enabled = starIcon != null;
        progressText.font = verses[0].percent.font;
        progressText.isRightToLeftText = false;
        Chapter current = catalog[chapter];
        // The last surah in each book has no successor. Show its full star capacity.
        int target = chapter + 1 < catalog.Length ? Required(current) : MaxStars * current.verses;
        string numbers = Earned(current) + "\u00A0/\u00A0" + target;
        if (JourneyLocalization.Language != 1)
        {
            char zero = JourneyLocalization.Language == 2 ? '٠' : '۰';
            for (int i = 0; i < 10; i++) numbers = numbers.Replace((char)('0' + i), (char)(zero + i));
        }
        progressText.text = numbers;
    }

    private void Render()
    {
        CancelScoreRestores();
        HideRecording();
        selected = -1;
        bool list = chapter < 0;
        chapterPage.SetActive(list);
        versePage.SetActive(!list);
        Card[] cards = list ? chapters : verses;
        int count = list ? catalog.Length : catalog[chapter].verses;
        int start = page * cards.Length;
        bool showNavigation = !list || count > cards.Length;
        previous.gameObject.SetActive(showNavigation);
        next.gameObject.SetActive(showNavigation);
        previous.interactable = page > 0;
        next.interactable = start + cards.Length < count;
        JourneyLocalizedText.Write(title, list ? "سوره‌ها" : catalog[chapter].title, !list);
        int lastUnlocked = list ? LastUnlocked() : -1;
        if (!list) ShowProgress();
        for (int i = 0; i < cards.Length; i++)
        {
            Card card = cards[i];
            card.button.gameObject.SetActive(start + i < count);
            if (start + i >= count) continue;
            if (list) { ShowChapter(card, start + i, start + i > lastUnlocked); continue; }
            Chapter current = catalog[chapter];
            int number = VerseNumber(i);
            JourneyLocalizedText.Write(card.text, number + "  " + repository.GetVerseDisplayText(current.number, number + current.dataOffset), true);
            JourneyLocalizedText.Write(card.status, "برای تلاوت بزن");
            card.percent.text = "—";
            float score = PlayerPrefs.GetFloat(ScoreKey(current, number), -1f);
            bool graded = score >= 0f;
            if (graded) JourneyLocalization.WritePercent(card.percent, score);
            SetStars(card, graded ? score : 0f);
        }
    }

    private void SetStars(Card card, float score)
    {
        int count = Stars(score);
        card.stars.sprite = count < starsByCount.Length ? starsByCount[count] : null;
        card.stars.enabled = card.stars.sprite != null;
    }

    private void Record(int slot)
    {
        if (voice.IsRecordPending || voice.IsAssessing || (voice.IsRecording && selected != slot)) return;
        if (scoreRestores[slot] != null)
        {
            StopCoroutine(scoreRestores[slot]);
            scoreRestores[slot] = null;
            ShowBest(slot, PlayerPrefs.GetFloat(ScoreKey(catalog[chapter], VerseNumber(slot))));
        }
        selected = slot;
        Chapter current = catalog[chapter];
        bool stopping = voice.IsRecording;
        if (!stopping) Feedback(null); // Stop any remaining open sound before capture.
        voice.RecordReaderVerse(current.number, VerseNumber(slot) + current.dataOffset,
            verses[slot].percent, verses[slot].status);
        if (stopping) Feedback(null);
        UpdateRecording();
    }

    private void Scored(float score)
    {
        if (!panel.activeSelf || selected < 0) return;
        HideRecording();
        string key = ScoreKey(catalog[chapter], VerseNumber(selected));
        float best = PlayerPrefs.GetFloat(key, -1f);
        if (score > best)
        {
            PlayerPrefs.SetFloat(key, score);
            PlayerPrefs.Save();
            ShowProgress();
        }
        SetStars(verses[selected], score);
        if (score < best)
            scoreRestores[selected] = StartCoroutine(RestoreBestAfterAttempt(selected, best));
    }

    private IEnumerator RestoreBestAfterAttempt(int slot, float best)
    {
        yield return new WaitForSecondsRealtime(2f);
        scoreRestores[slot] = null;
        ShowBest(slot, best);
    }

    private void ShowBest(int slot, float best)
    {
        Card card = verses[slot];
        voice.ShowReaderBest(card.percent, best);
        SetStars(card, best);
    }

    // Paging reuses the same cards for other verses, even across books.
    private void CancelScoreRestores()
    {
        if (scoreRestores == null) return;
        for (int i = 0; i < scoreRestores.Length; i++)
        {
            if (scoreRestores[i] == null) continue;
            StopCoroutine(scoreRestores[i]);
            scoreRestores[i] = null;
        }
    }
}
