using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Presentation only. JourneyChestPanel still owns questions, rewards, sounds,
// pausing, answer validation and completion for all ten chests.
[DisallowMultipleComponent]
public sealed class JourneyChestCartoonView : MonoBehaviour
{
    public Image progressFill;
    public GameObject resultArtwork;
    public TMP_Text resultCaption;
    public CanvasGroup feedbackGroup;
    public TMP_Text feedbackText;
    private float feedbackStarted;
    private bool lastCorrect;
    private bool contrastPending;
    private JourneyChestPanel quiz;
    private readonly Dictionary<Material, Material> neutralMaterials = new Dictionary<Material, Material>();
    public static readonly Color Ink = new Color32(19,35,59,255);
    public static readonly Color HeaderInk = new Color32(255,252,235,255);
    public static readonly Color PositiveInk = new Color32(9,65,40,255);
    public static readonly Color RetryInk = new Color32(111,37,26,255);

    private void Awake() { quiz = GetComponent<JourneyChestPanel>(); contrastPending = true; }

    public static void StyleText(TMP_Text text, Color color)
    {
        if (!text) return;
        text.enableVertexGradient = false;
        text.overrideColorTags = true;
        text.color = color;
    }

    private void ApplyInk(TMP_Text text, Color color)
    {
        if (!text) return;
        StyleText(text, color);
        // Localized font presets can carry a tinted face material; use a
        // shared neutral copy per source font, not per answer/per frame.
        Material source = text.font ? text.font.material : null;
        if (!source) return;
        if (!neutralMaterials.TryGetValue(source, out Material neutral))
        {
            neutral = new Material(source) { name = source.name + " (Chest contrast)" };
            if (neutral.HasProperty("_FaceColor")) neutral.SetColor("_FaceColor", Color.white);
            if (neutral.HasProperty("_OutlineWidth")) neutral.SetFloat("_OutlineWidth", 0f);
            neutral.DisableKeyword("OUTLINE_ON");
            neutral.DisableKeyword("UNDERLAY_ON");
            neutral.DisableKeyword("UNDERLAY_INNER");
            neutralMaterials.Add(source, neutral);
        }
        if (text.fontSharedMaterial != neutral) text.fontSharedMaterial = neutral;
    }

    private void LateUpdate()
    {
        if (!contrastPending) return;
        contrastPending = false;
        if (quiz)
        {
            ApplyInk(quiz.titleText, HeaderInk);
            ApplyInk(quiz.questionText, Ink);
            ApplyInk(quiz.progressText, Ink);
            ApplyInk(quiz.scoreText, Ink);
            if (quiz.answerButtons != null)
                foreach (var button in quiz.answerButtons)
                    if (button) ApplyInk(button.GetComponentInChildren<TMP_Text>(true), Ink);
        }
        ApplyInk(resultCaption, Ink);
        ApplyInk(feedbackText, lastCorrect ? PositiveInk : RetryInk);
    }

    private void OnDestroy()
    {
        foreach (Material material in neutralMaterials.Values)
            if (material) Destroy(material);
        neutralMaterials.Clear();
    }

    public void ResetFeedback()
    {
        if (feedbackGroup) feedbackGroup.gameObject.SetActive(false);
    }

    public void RefreshState(int answered, bool finished)
    {
        contrastPending = true;
        if (progressFill) progressFill.fillAmount = Mathf.Clamp01(answered / 10f);
        if (resultArtwork && resultArtwork.activeSelf != finished) resultArtwork.SetActive(finished);
        if (finished && resultCaption)
            JourneyLocalizedText.Write(resultCaption, JourneyLocalization.Choose(
                "آفرین! سفر قرآنی خود را ادامه بده", "Well done! Keep exploring the Quran", "أحسنت! واصل رحلتك مع القرآن"));
        if (feedbackGroup && feedbackGroup.gameObject.activeSelf) WriteFeedback();
    }

    public void ShowFeedback(bool correct)
    {
        if (!feedbackGroup || !feedbackText) return;
        lastCorrect = correct;
        feedbackStarted = Time.unscaledTime;
        feedbackGroup.gameObject.SetActive(true);
        feedbackGroup.alpha = 1f;
        WriteFeedback();
    }

    private void WriteFeedback()
    {
        if (!feedbackText) return;
        contrastPending = true;
        JourneyLocalizedText.Write(feedbackText, lastCorrect
            ? JourneyLocalization.Choose("آفرین! +۲۰", "Great! +20", "أحسنت! +٢٠")
            : JourneyLocalization.Choose("اشکالی نداره، ادامه بده!", "Keep going!", "لا بأس، واصل!"));
    }

    private void Update()
    {
        if (!feedbackGroup || !feedbackGroup.gameObject.activeSelf) return;
        float elapsed = Time.unscaledTime - feedbackStarted;
        if (elapsed >= 1.12f) { ResetFeedback(); return; }
        feedbackGroup.alpha = 1f - Mathf.Clamp01((elapsed - .82f) / .30f);
    }
}
