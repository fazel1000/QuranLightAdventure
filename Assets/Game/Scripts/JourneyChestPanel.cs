using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Keep this on the active canvas, not on the hidden Panel child.
public sealed class JourneyChestPanel : MonoBehaviour
{
    public GameObject panel;
    public CanvasGroup group;
    public TMP_Text titleText, questionText, progressText, scoreText;
    public Button[] answerButtons = new Button[4];
    [Min(0f)] public float resultSeconds = 1.5f;
    [Min(0.01f)] public float fadeSeconds = 0.4f;
    public const int PointsPerCorrectAnswer = 20;
    [Header("Reward")]
    public LightBrushPuzzle scoreTarget;
    [Header("Chest sounds (shared by all ten chests)")]
    public AudioClip chestClickSound;
    public AudioClip panelOpenSound;
    public AudioClip correctAnswerSound;
    public AudioClip wrongAnswerSound;
    public AudioClip panelCloseSound;
    [Range(0f, 1f)] public float soundVolume = 1f;
    [Tooltip("Optional mixer group for the dedicated UI sound source.")]
    public UnityEngine.Audio.AudioMixerGroup soundMixer;
    private AudioSource soundSource;
    private JourneyChestCartoonView cartoonView;
    private JourneyChestQuiz owner;
    private JourneyChestQuestionBank bank;
    private int start, question, score, lastAnswerFrame = -1;
    private bool finishing, ownsPause;
    private float savedTimeScale;
    private readonly UnityAction[] handlers = new UnityAction[4];
    public bool IsConfigured => panel && group && titleText && questionText && progressText && scoreText &&
        answerButtons != null && answerButtons.Length == 4 && System.Array.TrueForAll(answerButtons, b => b && b.GetComponentInChildren<TMP_Text>(true));
    private void Awake()
    {
        cartoonView = GetComponent<JourneyChestCartoonView>();
        for (int i = 0; i < 4; i++) { int answer = i; handlers[i] = () => Answer(answer); }
        if (panel) panel.SetActive(false);
    }
    private void OnEnable() { JourneyLocalization.Changed += Refresh; }
    public void PlayChestClick() => PlaySound(chestClickSound);
    private void PlaySound(AudioClip clip)
    {
        if (!clip || !isActiveAndEnabled) return;
        if (!soundSource)
        {
            // Live on the canvas, so hiding Panel never cuts off its closing sound.
            soundSource = gameObject.AddComponent<AudioSource>();
            soundSource.playOnAwake = false;
            soundSource.loop = false;
            soundSource.spatialBlend = 0f;
            soundSource.ignoreListenerPause = true;
        }
        soundSource.outputAudioMixerGroup = soundMixer;
        soundSource.PlayOneShot(clip, Mathf.Clamp01(soundVolume));
    }
    private void AwardCorrectAnswer()
    {
        if (!scoreTarget)
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                scoreTarget = root.GetComponentInChildren<LightBrushPuzzle>(true);
                if (scoreTarget) break;
            }
        // AddCoins updates both TotalScore and the saved wallet/HUD. Never add twice.
        if (scoreTarget) scoreTarget.AddCoins(PointsPerCorrectAnswer);
        else JourneyCoinWallet.Add(PointsPerCorrectAnswer);
    }
    public void Show(JourneyChestQuiz chest, JourneyChestQuestionBank data, int number)
    {
        if (owner || !IsConfigured) { chest.FinishQuiz(); return; }
        owner = chest; bank = data; start = (number - 1) * 10; question = score = 0; finishing = false;
        savedTimeScale = Time.timeScale; ownsPause = true; Time.timeScale = 0f;
        group.alpha = 1f; group.interactable = group.blocksRaycasts = true;
        for (int i = 0; i < 4; i++)
        { answerButtons[i].gameObject.SetActive(true); answerButtons[i].onClick.AddListener(handlers[i]); }
        if (cartoonView) cartoonView.ResetFeedback();
        panel.SetActive(true); lastAnswerFrame = Time.frameCount; Refresh();
        PlaySound(panelOpenSound);
    }
    private void Answer(int selected)
    {
        if (!owner || finishing || lastAnswerFrame == Time.frameCount || selected < 0 || selected > 3) return;
        lastAnswerFrame = Time.frameCount;
        bool correct = selected == bank.questions[start + question].correctIndex;
        if (correct)
        {
            score++;
            AwardCorrectAnswer();
            PlaySound(correctAnswerSound);
        }
        else PlaySound(wrongAnswerSound);
        if (cartoonView) cartoonView.ShowFeedback(correct);
        question++;
        if (question == 10)
        {
            owner.MarkCompleted();
            finishing = true;
            foreach (var button in answerButtons) button.gameObject.SetActive(false);
            Refresh(); StartCoroutine(FadeOut());
        }
        else Refresh();
    }
    private static void Write(TMP_Text text, string value) => JourneyLocalizedText.Write(text, value);
    private void Refresh()
    {
        if (!owner) return;
        if (cartoonView) cartoonView.RefreshState(question, finishing);
        Write(titleText, JourneyLocalization.Choose("صندوق سؤال ", "Question Chest ", "صندوق الأسئلة ") + owner.chestNumber);
        Write(progressText, Mathf.Min(question + 1, 10) + " / 10");
        Write(scoreText, JourneyLocalization.Choose("امتیاز: ", "Score: ", "النتيجة: ") + (score * PointsPerCorrectAnswer) + " / " + (10 * PointsPerCorrectAnswer));
        if (finishing) { Write(questionText, JourneyLocalization.Choose("آزمون تمام شد", "Quiz complete", "اكتمل الاختبار")); return; }
        var localized = bank.questions[start + question].Localized;
        Write(questionText, localized.question);
        for (int i = 0; i < 4; i++) Write(answerButtons[i].GetComponentInChildren<TMP_Text>(true), localized.options[i]);
    }
    private IEnumerator FadeOut()
    {
        group.interactable = false;
        yield return new WaitForSecondsRealtime(resultSeconds);
        float elapsed = 0f;
        while (elapsed < fadeSeconds)
        { elapsed += Time.unscaledDeltaTime; group.alpha = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.01f, fadeSeconds)); yield return null; }
        PlaySound(panelCloseSound);
        var chest = owner; Hide(); if (chest) chest.FinishQuiz();
    }
    private void Hide()
    {
        if (answerButtons != null)
            for (int i = 0; i < Mathf.Min(4, answerButtons.Length); i++)
                if (answerButtons[i] && handlers[i] != null) answerButtons[i].onClick.RemoveListener(handlers[i]);
        if (cartoonView) cartoonView.ResetFeedback();
        if (panel) panel.SetActive(false);
        if (ownsPause) { Time.timeScale = savedTimeScale; ownsPause = false; }
        owner = null;
    }
    public void Cancel(JourneyChestQuiz chest)
    { if (owner != chest || !owner) return; StopAllCoroutines(); Hide(); }
    private void OnDisable()
    {
        JourneyLocalization.Changed -= Refresh; StopAllCoroutines();
        var chest = owner; Hide(); if (chest) chest.FinishQuiz();
    }
}
