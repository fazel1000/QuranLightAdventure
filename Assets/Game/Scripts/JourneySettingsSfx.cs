using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Bind on page entry, after the desktop and graphics controls have been built.
// One shared menu source and six short, cached, mono cues. No Update polling.
[DisallowMultipleComponent]
public sealed class JourneySettingsSfx : MonoBehaviour, IPointerEnterHandler
{
    private JourneyUIFeedback feedback;
    private Button button;
    private AudioClip click;
    private static AudioClip hover, select, page, back, reset, save;
    private static float nextHover;
    private static int clickFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTimers()
    {
        nextHover = 0;
        clickFrame = -1;
    }

    private static AudioClip Load(string cue) => Resources.Load<AudioClip>("JourneySettingsFX/" + cue);

    internal static void Bind(RectTransform root, JourneyUIFeedback source)
    {
        if (!source || !root) return;
        if (!select)
        {
            hover = Load("Hover");
            select = Load("Select");
            page = Load("Page");
            back = Load("Back");
            reset = Load("Reset");
            save = Load("Save");
        }
        nextHover = Time.unscaledTime + .15f;
        foreach (var b in root.GetComponentsInChildren<Button>(true))
        {
            var sound = b.GetComponent<JourneySettingsSfx>();
            if (!sound) sound = b.gameObject.AddComponent<JourneySettingsSfx>();
            sound.feedback = source;
            sound.button = b;
            switch (b.name.Trim().ToLowerInvariant())
            {
                case "left arrow": case "right arrow": sound.click = page; break;
                case "cancel": case "back": case "close": sound.click = back; break;
                case "save": case "apply": sound.click = save; break;
                case "defaults": case "reset": sound.click = reset; break;
                default: sound.click = select; break;
            }
            b.onClick.RemoveListener(sound.Play);
            b.onClick.AddListener(sound.Play);
        }
    }

    private void Play()
    {
        // A successful click can already have hidden its own panel.
        if (!feedback || clickFrame == Time.frameCount) return;
        clickFrame = Time.frameCount;
        nextHover = Time.unscaledTime + .15f;
        feedback.PlaySettingsCue(click);
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (!JourneyPlatformControls.IsDesktop || !feedback || !button ||
            !button.isActiveAndEnabled || !button.IsInteractable() || Time.unscaledTime < nextHover) return;
        nextHover = Time.unscaledTime + .115f;
        feedback.PlaySettingsCue(hover);
    }

    private void OnDestroy()
    {
        if (button) button.onClick.RemoveListener(Play);
    }
}
