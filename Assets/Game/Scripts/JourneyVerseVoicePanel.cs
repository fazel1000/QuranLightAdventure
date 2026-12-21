using System;
using System.Collections;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public sealed class JourneyVerseVoicePanel : MonoBehaviour
{
    [Header("Shared services (assigned by setup menu)")]
    [SerializeField] private QuranAssessmentEngine assessmentEngine;
    [SerializeField] private QuranJsonRepository repository;
    [SerializeField] private JourneyVoiceRecorder recorder;
    [SerializeField] private AudioSource verseAudioSource;

    [Header("Verse - JSON numbering includes Bismillah")]
    [SerializeField, Range(1, 114)] private int surahNumber = 112;
    [Tooltip("For Ikhlas: 1 = Bismillah, 2 = Qul huwa Allahu ahad, ... 5 = last verse.")]
    [SerializeField, Min(1)] private int verseNumber = 2;
    [SerializeField] private AudioClip verseAudio;

    [Header("UI - assign two Buttons and an RTL TMP text")]
    [SerializeField] private Button playButton;
    [SerializeField] private Button recordButton;
    [SerializeField] private TMP_Text percentText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text verseText;
    [SerializeField] private Image recordIcon;
    [SerializeField] private Sprite idleRecordSprite;
    [SerializeField] private Sprite stopRecordSprite;
    [SerializeField] private bool usePersianDigits = true;

    [Header("Percent Text font sizes")]
    [SerializeField, Min(1f)] private float statusFontSize = 24f;
    [SerializeField, Min(1f)] private float percentFontSize = 48f;

    [Header("Optional background music to pause during listening / recording")]
    [SerializeField] private AudioSource backgroundMusic;

    [Header("Praise after a score above the threshold")]
    [SerializeField, Range(0f, 100f)] private float praiseThreshold = 60f;
    [SerializeField] private AudioSource praiseSource;
    [SerializeField] private AudioClip persianPraise, englishPraise, arabicPraise;
    private Coroutine praiseRoutine;
    private float? visibleScore;
    [Header("Result - only fired after successful assessment")]
    [SerializeField] private UnityEvent<float> onScoreReady = new UnityEvent<float>();
    public float LastScore { get; private set; }
    private bool preparing, assessing, requestingPermission, ready, musicPaused;
    private int generation;
    private Task<string> preparation;

    public JourneyVoiceBoard CurrentBoard { get; private set; }
    public bool IsPlaying => verseAudioSource != null && verseAudioSource.isPlaying;
    public bool IsRecording => recorder != null && recorder.IsRecording;
    public bool IsRecordPending => requestingPermission;
    public bool IsAssessing => assessing;
    public bool IsReady => ready && !preparing;
    public bool IsPreparing => preparing;
    public string LastPreparationError { get; private set; }
    public string PreparationStatus => IsReady ? "آمادهٔ ضبط" : preparing
        ? (assessmentEngine != null ? assessmentEngine.PreparationStage : "در حال آماده شدن مدل…")
        : !string.IsNullOrEmpty(LastPreparationError) ? "خطای مدل: " + LastPreparationError : "مدل هنوز آماده نیست";
    public bool IsAudioBusy => isActiveAndEnabled && (requestingPermission || assessing ||
        (recorder != null && recorder.IsRecording) || (verseAudioSource != null && verseAudioSource.isPlaying) || (praiseSource != null && praiseSource.isPlaying));
    public event Action<float> ScoreEvaluated;
    // A real captured clip, after the microphone stops; independent of assessment score.
    public event Action<JourneyVoiceBoard, int, int> RecordingCaptured;
    private float recordingPressDelay;
    private Coroutine recordingRequest;

    // Preserve compatibility with the earlier one-verse assets.
    public bool SelectBoard(JourneyVoiceBoard board, JourneyVerseDefinition definition,
        TMP_Text verseLabel, TMP_Text percentLabel, TMP_Text statusLabel, float pressDelay)
    {
        return definition != null && SelectBoard(board, definition.surahNumber,
            definition.verseNumber, definition.verseAudio, definition.displayText,
            verseLabel, percentLabel, statusLabel, pressDelay);
    }

    public bool SelectBoard(JourneyVoiceBoard board, int selectedSurah, int selectedVerse,
        AudioClip selectedAudio, string displayOverride, TMP_Text verseLabel,
        TMP_Text percentLabel, TMP_Text statusLabel, float pressDelay)
    {
        if (!isActiveAndEnabled || board == null || readerOpen) return false;
        if (assessing || requestingPermission || IsRecording) return CurrentBoard == board;
        bool changed = CurrentBoard != board || surahNumber != selectedSurah || verseNumber != selectedVerse;
        if (changed && verseAudioSource != null) verseAudioSource.Stop();
        CurrentBoard = board;
        surahNumber = selectedSurah;
        verseNumber = selectedVerse;
        verseAudio = selectedAudio;
        verseText = verseLabel;
        percentText = percentLabel;
        statusText = statusLabel;
        recordingPressDelay = Mathf.Max(0f, pressDelay);
        if (verseText != null) JourneyLocalizedText.Write(verseText, GetDisplayText(selectedSurah, selectedVerse, displayOverride), true);
        if (changed) SetPercent(null);
        return true;
    }

    public string GetDisplayText(JourneyVerseDefinition definition)
    {
        return definition == null ? string.Empty : GetDisplayText(definition.surahNumber,
            definition.verseNumber, definition.displayText);
    }

    public string GetDisplayText(int selectedSurah, int selectedVerse, string displayOverride)
    {
        if (!string.IsNullOrEmpty(displayOverride)) return displayOverride;
        return repository != null && repository.IsReady
            ? repository.GetVerseDisplayText(selectedSurah, selectedVerse) : string.Empty;
    }

    private bool readerOpen;
    public bool OpenReader()
    {
        if (!isActiveAndEnabled || IsAudioBusy) return false;
        if (CurrentBoard != null) DeselectBoard(CurrentBoard);
        readerOpen = true;
        return true;
    }

    public void RecordReaderVerse(int surah, int dataVerse, TMP_Text score, TMP_Text status)
    {
        if (!readerOpen || IsAssessing || IsRecordPending) return;
        if (!IsRecording)
        {
            surahNumber = surah;
            verseNumber = dataVerse;
            verseAudio = null;
            recordingPressDelay = 0f;
            percentText = score;
            statusText = status;
            if (!IsReady)
            {
                SetStatus(PreparationStatus);
                if (!IsPreparing) RetryPreparation();
                return;
            }
        }
        ToggleRecording();
    }

    public void ShowReaderBest(TMP_Text target, float best)
    {
        if (!readerOpen || !target) return;
        // A language refresh must not bring back the lower attempt.
        if (target == percentText) visibleScore = best;
        JourneyLocalization.WritePercent(target, best);
    }

    public void ReleaseReaderVerse()
    {
        if (!readerOpen) return;
        CancelBoard(null);
        percentText = statusText = verseText = null;
        visibleScore = null;
        lastStatusMessage = null;
    }

    public void CloseReader()
    {
        ReleaseReaderVerse();
        readerOpen = false;
    }

    public void CancelBoard(JourneyVoiceBoard board)
    {
        if (CurrentBoard != board) return;
        StopPraise();
        if (recordingRequest != null) StopCoroutine(recordingRequest);
        recordingRequest = null;
        requestingPermission = false;
        if (recorder != null) recorder.Cancel();
        if (verseAudioSource != null) verseAudioSource.Stop();
        // Invalidate an assessment result without interrupting model preparation.
        if (assessing) generation++;
        ResumeMusic();
        SetStatus("ضبط لغو شد");
    }
    // Release old UI references before a multi-verse board changes its verse.
    public void DeselectBoard(JourneyVoiceBoard board)
    {
        if (CurrentBoard != board) return;
        CancelBoard(board);
        CurrentBoard = null;
        verseText = percentText = statusText = null;
        visibleScore = null; lastStatusMessage = null;
    }

    private void OnEnable()
    {
        JourneyLocalization.Changed += RefreshStatusLanguage;
        RefreshStatusLanguage();
        ready = false;
        preparing = true;
        if (playButton != null) playButton.onClick.AddListener(PlayVerse);
        if (recordButton != null) recordButton.onClick.AddListener(ToggleRecording);
        if (recorder != null) recorder.RecordingFinished += HandleRecording;
        SetPercent(null);
        RefreshButtons();
        StartCoroutine(PrepareAfterAwake());
    }

    private IEnumerator PrepareAfterAwake()
    {
        yield return null;
        Prepare();
    }

    private async void Prepare()
    {
        int version = generation;
        preparing = true;
        LastPreparationError = null;
        SetStatus("در حال آماده شدن…");
        try
        {
            if (assessmentEngine == null || repository == null || recorder == null || verseAudioSource == null)
                throw new InvalidOperationException("Assign the shared voice services using the setup menu.");
            if (preparation == null) preparation = assessmentEngine.EnsureReadyAsync();
            string error = await preparation;
            if (this == null || version != generation || !isActiveAndEnabled) return;
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            QuranVerseJsonData verse;
            if (!repository.TryGetVerse(surahNumber, verseNumber, out verse))
                throw new InvalidOperationException("Selected verse is missing from Quran JSON.");
            if (CurrentBoard == null && verseText != null) JourneyLocalizedText.Write(verseText, repository.GetVerseDisplayText(surahNumber, verseNumber), true);
            ready = true;
            SetStatus("آمادهٔ ضبط");
        }
        catch (Exception ex)
        {
            if (this != null && version == generation)
            {
                ready = false;
                LastPreparationError = ex.Message;
                SetStatus("خطای آماده‌سازی مدل: " + ex.Message);
                Debug.LogException(ex, this);
                preparation = null;
            }
        }
        finally
        {
            if (this != null && version == generation) { preparing = false; RefreshButtons(); }
        }
    }

    public void RetryPreparation() { if (!preparing && !assessing) Prepare(); }

    public void PlayVerse()
    {
        StopPraise();
        if (!isActiveAndEnabled || assessing || requestingPermission ||
            (recorder != null && recorder.IsRecording) || verseAudioSource == null || verseAudio == null) return;
        PauseMusic();
        verseAudioSource.Stop();
        verseAudioSource.clip = verseAudio;
        verseAudioSource.Play();
        SetStatus("گوش کن و سپس بخوان");
    }

    public void ToggleRecording()
    {
        if (!isActiveAndEnabled || !ready || preparing || assessing || requestingPermission || recorder == null) return;
        if (recorder.IsRecording) { recorder.Finish(); return; }
        if (CurrentBoard != null && !CurrentBoard.CanRecord) { SetStatus(CurrentBoard.RecordingLockedMessage); return; }
        StopPraise();
        recordingRequest = StartCoroutine(RequestAndRecord());
    }

    private IEnumerator RequestAndRecord()
    {
        requestingPermission = true;
        RefreshButtons();
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
        {
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            bool answered = false;
            callbacks.PermissionGranted += _ => answered = true;
            callbacks.PermissionDenied += _ => answered = true;
            callbacks.PermissionDeniedAndDontAskAgain += _ => answered = true;
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, callbacks);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!answered && Time.realtimeSinceStartup < deadline) yield return null;
        }
        bool permitted = UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#elif UNITY_IOS || UNITY_WEBGL
        yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
        bool permitted = Application.HasUserAuthorization(UserAuthorization.Microphone);
#else
        bool permitted = true;
        yield return null;
#endif
        if (!permitted) requestingPermission = false;
        if (!permitted) { SetStatus("اجازهٔ دسترسی به میکروفون لازم است"); RefreshButtons(); yield break; }
        if (verseAudioSource != null) verseAudioSource.Stop();
        PauseMusic();
        if (recordingPressDelay > 0f) yield return new WaitForSecondsRealtime(recordingPressDelay);
        requestingPermission = false;
        recordingRequest = null;
        if (CurrentBoard != null && !CurrentBoard.CanRecord) { SetStatus(CurrentBoard.RecordingLockedMessage); ResumeMusic(); RefreshButtons(); yield break; }
        try
        {
            if (recorder.Begin()) { SetPercent(null); SetStatus("در حال ضبط… برای پایان دوباره بزن"); }
            else { SetStatus("میکروفون در دسترس نیست"); ResumeMusic(); }
        }
        catch (Exception ex) { SetStatus("ضبط شروع نشد"); ResumeMusic(); Debug.LogException(ex, this); }
        RefreshButtons();
    }

    private async void HandleRecording(AudioClip clip)
    {
        int version = generation;
        if (!isActiveAndEnabled || assessing) { if (clip != null) Destroy(clip); return; }
        if (clip == null) { SetStatus("صدایی ضبط نشد؛ دوباره تلاش کن"); RefreshButtons(); ResumeMusic(); return; }
        int selectedSurah = surahNumber, selectedVerse = verseNumber;
        assessing = true;
        SetStatus("در حال بررسی…");
        RefreshButtons();
        try
        {
            RecordingCaptured?.Invoke(CurrentBoard, selectedSurah, selectedVerse);
            QuranAssessmentResult result = await assessmentEngine.AssessAsync(selectedSurah, selectedVerse, clip);
            if (this == null || version != generation || !isActiveAndEnabled) return;
            if (!result.success) throw new InvalidOperationException(result.error);
            LastScore = result.score;
            SetPercent(LastScore);
            SetStatus("بررسی انجام شد");
            ScoreEvaluated?.Invoke(LastScore);
            onScoreReady.Invoke(LastScore);
            if (LastScore > praiseThreshold) PlayPraise();
        }
        catch (Exception ex)
        {
            if (this != null && version == generation)
            {
                SetPercent(null);
                SetStatus("بررسی انجام نشد؛ دوباره تلاش کن");
                Debug.LogException(ex, this);
            }
        }
        finally
        {
            if (clip != null) Destroy(clip);
            if (this != null)
            {
                assessing = false;
                if (isActiveAndEnabled) RefreshButtons();
                ResumeMusic();
            }
        }
    }

    private void Update()
    {
        RefreshButtons();
        if (!assessing && !requestingPermission && (recorder == null || !recorder.IsRecording) &&
            (verseAudioSource == null || !verseAudioSource.isPlaying)) ResumeMusic();
    }

    private void RefreshButtons()
    {
        bool recording = recorder != null && recorder.IsRecording;
        if (playButton != null) playButton.interactable = !assessing && !requestingPermission && !recording && verseAudio != null;
        if (recordButton != null) recordButton.interactable = ready && !preparing && !assessing && !requestingPermission;
        if (recordIcon != null)
        {
            Sprite icon = recording ? stopRecordSprite : idleRecordSprite;
            if (icon != null) recordIcon.sprite = icon;
        }
    }
    private string lastStatusMessage;
    private void RefreshStatusLanguage()
    {
        if (visibleScore.HasValue && percentText != null && (lastStatusMessage == null || lastStatusMessage == "بررسی انجام شد"))
            JourneyLocalization.WritePercent(percentText, visibleScore.Value);
        if (!string.IsNullOrEmpty(lastStatusMessage)) SetStatus(lastStatusMessage);
    }
    private void SetStatus(string text)
    {
        lastStatusMessage = text;
        text = JourneyLocalization.Translate(text);
        if (statusText != null && statusText != percentText) JourneyLocalizedText.Write(statusText, text);
        else if (percentText != null && lastStatusMessage != "بررسی انجام شد")
        {
            ApplyPercentTextSize(statusFontSize);
            JourneyLocalizedText.Write(percentText, text);
        }
    }
    private void SetPercent(float? score)
    {
        lastStatusMessage = null;
        if (percentText == null) return;
        visibleScore = score;
        ApplyPercentTextSize(score.HasValue ? percentFontSize : statusFontSize);
        if (score.HasValue) JourneyLocalization.WritePercent(percentText, score.Value);
        else percentText.text = "—";
    }

    private void ApplyPercentTextSize(float size)
    {
        if (readerOpen || percentText == null) return;
        percentText.enableAutoSizing = false;
        percentText.fontSize = Mathf.Max(1f, size);
        JourneyLanguageTextStyle.ApplyTo(percentText, false, size);
    }
    private void PlayPraise()
    {
        StopPraise();
        AudioClip clip = JourneyLocalization.Language == 1 ? englishPraise : JourneyLocalization.Language == 2 ? arabicPraise : persianPraise;
        if (clip == null) return;
        if (praiseSource == null) { praiseSource = gameObject.AddComponent<AudioSource>(); praiseSource.playOnAwake = false; praiseSource.spatialBlend = 0f; }
        PauseMusic();
        praiseSource.clip = clip; praiseSource.loop = false; praiseSource.Play();
        praiseRoutine = StartCoroutine(WaitForPraise());
    }
    private IEnumerator WaitForPraise()
    {
        while (praiseSource != null && praiseSource.isPlaying) yield return null;
        praiseRoutine = null;
        if (!IsRecording && !IsPlaying && !requestingPermission) ResumeMusic();
    }
    private void StopPraise()
    {
        if (praiseRoutine != null) StopCoroutine(praiseRoutine);
        praiseRoutine = null;
        if (praiseSource != null) praiseSource.Stop();
    }
    private void PauseMusic()
    {
        if (backgroundMusic != null && backgroundMusic.isPlaying) { backgroundMusic.Pause(); musicPaused = true; }
    }
    private void ResumeMusic()
    {
        if (praiseSource != null && praiseSource.isPlaying) return;
        if (musicPaused && backgroundMusic != null) backgroundMusic.UnPause();
        musicPaused = false;
    }
    private void OnApplicationPause(bool paused)
    {
        if (paused && recorder != null && recorder.IsRecording)
        { recorder.Cancel(); SetStatus("ضبط لغو شد"); RefreshButtons(); }
    }
    private void OnDisable()
    {
        JourneyLocalization.Changed -= RefreshStatusLanguage;
        StopPraise();
        generation++;
        StopAllCoroutines();
        requestingPermission = preparing = false;
        if (playButton != null) playButton.onClick.RemoveListener(PlayVerse);
        if (recordButton != null) recordButton.onClick.RemoveListener(ToggleRecording);
        if (recorder != null) { recorder.RecordingFinished -= HandleRecording; recorder.Cancel(); }
        if (verseAudioSource != null) verseAudioSource.Stop();
        ResumeMusic();
    }
}
