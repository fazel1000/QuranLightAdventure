using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Reskins the authored shared chest canvas without replacing any original
/// buttons, labels, audio, quiz references or localized font assets.</summary>
public static class JourneyChestCartoonSetup
{
    private const string SceneName = "First Grade of Elementary School";
    private const string ArtFolder = "Assets/Game/ChestCartoon/Art/";
    private const string DecorName = "Journey Cartoon Chest Art";
    private const string GemName = "Cartoon Option Gem";
    private static readonly Color Ink = JourneyChestCartoonView.Ink;

    [MenuItem("Quran Kids/Chests/Apply Cartoon UI and Double Shrine Width")]
    public static void ApplyBoth()
    {
        if (!TryScene(out Scene scene)) return;
        ApplyTheme(scene);
        DoubleShrines(scene);
    }

    [MenuItem("Quran Kids/Chests/Apply Cartoon Quran Theme")]
    public static void ApplyThemeOnly()
    {
        if (TryScene(out Scene scene)) ApplyTheme(scene);
    }

    [MenuItem("Quran Kids/Quran Shrines/Double Four Shrine Widths")]
    public static void DoubleShrinesOnly()
    {
        if (TryScene(out Scene scene)) DoubleShrines(scene);
    }

    private static bool TryScene(out Scene scene)
    {
        scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Exit Play Mode before changing Chest UI or shrine size.");
            return false;
        }
        if (scene.name != SceneName)
        {
            Debug.LogError("Open " + SceneName + " first.");
            return false;
        }
        return true;
    }

    private static T[] All<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    private static void DoubleShrines(Scene scene)
    {
        // Scale each existing instance from its actual, artist-set size.
        // The common parent is never scaled (which would move the shrines).
        var shrines = All<JourneyQuranShrine>(scene)
            .Where(s => s.reader && s.reader.gameObject.scene == scene).ToArray();
        if (shrines.Length != 4)
        {
            Debug.LogError("Expected four placed Quran shrines, found " + shrines.Length +
                ". Use Quran Kids > Quran Shrines > Build and Place Four Shrines first.");
            return;
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup(), changed = 0;
        Undo.SetCurrentGroupName("Double four Quran shrine footprints");
        foreach (var shrine in shrines)
        {
            if (shrine.cartoonDoubleFootprintApplied) continue;
            Undo.RecordObjects(new UnityEngine.Object[] { shrine, shrine.transform }, "Double shrine X and Z");
            Vector3 scale = shrine.transform.localScale;
            shrine.transform.localScale = new Vector3(scale.x * 2f, scale.y, scale.z * 2f);
            shrine.cartoonDoubleFootprintApplied = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(shrine);
            PrefabUtility.RecordPrefabInstancePropertyModifications(shrine.transform);
            changed++;
        }
        Undo.CollapseUndoOperations(group);
        if (changed > 0) EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Quran Shrines: doubled width/depth of " + changed +
            " of four shrines. Height, position, illumination settings and book references were preserved.");
    }

    private sealed class Art
    {
        public Sprite sky, card, title, question, button, pill, track, fill, chest, victory;
        public Sprite[] gems;
        public bool Ready => sky && card && title && question && button && pill && track && fill && chest &&
            victory && gems.All(s => s);

        public Art()
        {
            sky = Load("SkyGarden"); card = Load("IvoryCard"); title = Load("TitlePlaque");
            question = Load("QuestionCard"); button = Load("AnswerButton"); pill = Load("InfoPill");
            track = Load("ProgressTrack"); fill = Load("ProgressFill"); chest = Load("ChestIcon");
            victory = Load("VictoryChest");
            gems = new[] { Load("OptionStar"), Load("OptionMoon"), Load("OptionDiamond"), Load("OptionFlower") };
        }

        private static Sprite Load(string name) =>
            AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + name + ".png");
    }

    private static void ApplyTheme(Scene scene)
    {
        var panels = All<JourneyChestPanel>(scene);
        if (panels.Length != 1 || !panels[0].IsConfigured)
        {
            Debug.LogError("Expected one configured Question Chest UI; no changes made.");
            return;
        }
        JourneyChestPanel ui = panels[0];
        RectTransform panel = ui.panel.transform as RectTransform;
        Image background = ui.panel.GetComponent<Image>();
        if (!panel || !background || !ui.GetComponent<Canvas>())
        {
            Debug.LogError("Question Chest UI is missing its canvas or panel Image.");
            return;
        }
        var labels = ui.answerButtons.Select(b => b.GetComponentInChildren<TMP_Text>(true)).ToArray();
        var buttonImages = ui.answerButtons.Select(b => b.GetComponent<Image>()).ToArray();
        if (labels.Any(t => !t) || buttonImages.Any(t => !t))
        {
            Debug.LogError("Every answer button must have an Image and a TMP label."); return;
        }

        Art sprites = new Art();
        if (!sprites.Ready)
        {
            Debug.LogError("Chest Cartoon art is missing or not imported as Sprite. Wait for import and retry.");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply child-friendly Quran chest theme");
        Undo.RecordObjects(new UnityEngine.Object[] { panel, background }, "Set full-screen chest background");
        Anchor(panel, 0, 0, 1, 1);
        SetImage(background, sprites.sky, false, true);
        background.preserveAspect = false; // Artwork was composed with wide-landscape gutters.

        // Delete only UI artwork generated by this tool, never authored labels/buttons.
        Transform old = panel.Find(DecorName);
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        var decor = RectObject(DecorName, panel, 0, 0, 1, 1);
        decor.SetAsFirstSibling();

        Picture("Ivory and gold quiz card", decor, sprites.card, .155f, .065f, .845f, .94f, true);
        Picture("Teal title plaque", decor, sprites.title, .263f, .838f, .737f, .963f, true);
        Picture("Illustrated treasure chest", decor, sprites.chest, .193f, .826f, .311f, .969f, false, true);
        Picture("Header star medallion", decor, sprites.gems[0], .699f, .839f, .795f, .952f, false, true);
        Picture("Question progress pill", decor, sprites.pill, .198f, .747f, .365f, .829f, true);
        Picture("Score pill", decor, sprites.pill, .635f, .747f, .802f, .829f, true);
        Picture("Progress track", decor, sprites.track, .372f, .767f, .628f, .809f, true);
        var fill = Picture("Progress gold fill", decor, sprites.fill, .379f, .773f, .621f, .803f, false);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;

        Picture("Question parchment", decor, sprites.question, .197f, .571f, .803f, .737f, true);

        // Retain exact original references read/written by JourneyChestPanel.
        LayoutText(ui.titleText, panel, .306f,.85f,.694f,.946f, JourneyChestCartoonView.HeaderInk, 64, 34);
        LayoutText(ui.questionText, panel, .221f,.591f,.779f,.720f, Ink, 55, 27);
        LayoutText(ui.progressText, panel, .209f,.763f,.354f,.817f, Ink, 38, 22);
        LayoutText(ui.scoreText, panel, .643f,.759f,.794f,.817f, Ink, 36, 20);

        for (int i=0; i<4; ++i)
        {
            Button button = ui.answerButtons[i];
            RectTransform rect = button.transform as RectTransform;
            Undo.RecordObjects(new UnityEngine.Object[] { button, rect, buttonImages[i] }, "Style answer button");
            if (rect.parent != panel) Undo.SetTransformParent(rect, panel, "Move answer into panel");
            float bottom = .465f - i*.102f;
            Anchor(rect, .209f,bottom,.791f,bottom+.091f);
            SetImage(buttonImages[i], sprites.button, true, true);
            button.targetGraphic = buttonImages[i];
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(.91f,1f,.98f);
            colors.selectedColor = new Color(.95f,1f,.96f);
            colors.pressedColor = new Color(.75f,.92f,.88f);
            colors.disabledColor = new Color(.65f,.72f,.70f);
            colors.colorMultiplier = 1f; colors.fadeDuration = .10f;
            button.colors = colors;
            Transform oldGem = rect.Find(GemName);
            if (oldGem) Undo.DestroyObjectImmediate(oldGem.gameObject);
            Picture(GemName, rect, sprites.gems[i], .018f,.05f,.113f,.94f,false,true);
            LayoutText(labels[i],rect,.131f,.076f,.966f,.92f,Ink,46,25);
        }

        // One lightweight result composition shown only after the final answer.
        RectTransform complete = RectObject("Completion celebration", decor, .218f,.157f,.782f,.557f);
        Picture("Open treasure and stars", complete, sprites.victory, .10f,.085f,.90f,.94f,false,true);
        TMP_Text resultCaption = CloneLabel(ui.progressText, "Localized completion caption", complete);
        LayoutText(resultCaption,complete,.035f,0f,.965f,.22f,Ink,39,24);
        JourneyLocalizedText.Write(resultCaption, JourneyLocalization.Choose(
            "آفرین! سفر قرآنی خود را ادامه بده","Well done! Keep exploring the Quran","أحسنت! واصل رحلتك مع القرآن"));
        complete.gameObject.SetActive(false);

        RectTransform toast = RectObject("Gentle answer feedback", decor, .27f,.077f,.73f,.147f);
        var groupFade = Undo.AddComponent<CanvasGroup>(toast.gameObject);
        groupFade.interactable = groupFade.blocksRaycasts = false;
        Picture("Feedback ivory pill", toast, sprites.pill, 0, 0, 1, 1, true);
        TMP_Text feedbackText = CloneLabel(ui.progressText, "Localized answer feedback", toast);
        LayoutText(feedbackText, toast, .07f,.06f,.93f,.92f, Ink, 35, 23);
        toast.gameObject.SetActive(false);

        var view = ui.GetComponent<JourneyChestCartoonView>();
        if (!view) view = Undo.AddComponent<JourneyChestCartoonView>(ui.gameObject);
        Undo.RecordObject(view, "Assign cartoon view references");
        view.progressFill = fill;
        view.resultArtwork = complete.gameObject;
        view.resultCaption = resultCaption;
        view.feedbackGroup = groupFade;
        view.feedbackText = feedbackText;

        // The quiz itself is still opened by JourneyChestPanel, not by this tool.
        Undo.RecordObject(panel.gameObject,"Keep quiz closed until chest interaction");
        panel.gameObject.SetActive(false);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = ui.gameObject;
        Debug.Log("Cartoon chest UI styled. Ten chests share this canvas. Original question, answer, score and audio bindings are intact. Save the scene.", ui);
    }

    // Sprite art is shared and 9-sliced rather than generating individual
    // high-resolution button images at runtime. All decorations ignore raycasts.
    private static RectTransform RectObject(string name, Transform parent,
        float x1, float y1, float x2, float y2)
    {
        var go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        go.transform.SetParent(parent,false);
        RectTransform rect = (RectTransform)go.transform;
        Anchor(rect,x1,y1,x2,y2);
        return rect;
    }

    private static Image Picture(string name, Transform parent, Sprite sprite,
        float x1,float y1,float x2,float y2,bool sliced,bool preserve = false)
    {
        RectTransform rect = RectObject(name,parent,x1,y1,x2,y2);
        var image = Undo.AddComponent<Image>(rect.gameObject);
        SetImage(image,sprite,sliced,false);
        image.preserveAspect = preserve;
        return image;
    }

    private static void SetImage(Image image,Sprite sprite,bool sliced,bool raycast)
    {
        image.sprite = sprite;
        image.overrideSprite = null;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.color = Color.white;
        image.pixelsPerUnitMultiplier = 1f;
        image.raycastTarget = raycast;
    }

    private static void Anchor(RectTransform rect,float x1,float y1,float x2,float y2)
    {
        rect.anchorMin = new Vector2(x1,y1); rect.anchorMax = new Vector2(x2,y2);
        rect.pivot = new Vector2(.5f,.5f); rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
    }

    private static TMP_Text CloneLabel(TMP_Text source,string name,Transform parent)
    {
        var go = UnityEngine.Object.Instantiate(source.gameObject,parent,false);
        go.name = name;
        Undo.RegisterCreatedObjectUndo(go,"Create cartoon label");
        go.SetActive(true);
        return go.GetComponent<TMP_Text>();
    }

    private static void LayoutText(TMP_Text text,Transform parent,float x1,float y1,float x2,float y2,
        Color color,float max,float min)
    {
        Undo.RecordObjects(new UnityEngine.Object[] { text,text.rectTransform }, "Style localized quiz text");
        if (text.transform.parent != parent) Undo.SetTransformParent(text.transform,parent,"Layout label");
        Anchor(text.rectTransform,x1,y1,x2,y2);
        var style = text.GetComponent<JourneyLanguageTextStyle>();
        if (style)
        {
            // Prevent a previously fixed language font size from undoing the
            // responsive layout. The family's actual three fonts are untouched.
            Undo.RecordObject(style,"Enable responsive localized sizing");
            if (style.persian != null) style.persian.fontSize = 0f;
            if (style.english != null) style.english.fontSize = 0f;
            if (style.arabic != null) style.arabic.fontSize = 0f;
        }
        JourneyChestCartoonView.StyleText(text, color);
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSize = max;
        text.fontSizeMin = min; text.fontSizeMax = max;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.margin = Vector4.zero;
        text.raycastTarget = false;
    }
}
