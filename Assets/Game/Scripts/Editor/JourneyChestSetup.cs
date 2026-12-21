#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using RTLTMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class JourneyChestSetup
{
    private const string Source = "Assets/Animated PBR Chest Demo/";
    private const string ControllerPath = "Assets/Game/Data/JourneyQuestionChest.controller";
    private const string BankPath = "Assets/Game/Data/JourneyChestQuestions.json";
    private const string GlowPath = "Assets/Game/Shaders/JourneyChestGlow.shader";
    private static T[] All<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    [MenuItem("Quran Kids/Chests/Reset Completed Chests")]
    private static void ResetCompletedChests()
    {
        var scene = SceneManager.GetActiveScene();
        if (!EditorUtility.DisplayDialog("Reset completed chests",
            "Close all ten chests in " + scene.name + " for the next Play session? Coins, recitation records and player position will be kept.",
            "Reset chests", "Cancel")) return;
        for (int i = 1; i <= 10; i++)
            PlayerPrefs.DeleteKey(JourneyPlayProgress.Key(scene, "Chest." + i));
        PlayerPrefs.Save();
    }

    [MenuItem("Quran Kids/Chests/Reset Completed Chests", true)]
    private static bool CanResetCompletedChests() =>
        !EditorApplication.isPlayingOrWillChangePlaymode && All<JourneyChestQuiz>(SceneManager.GetActiveScene()).Length > 0;

    [MenuItem("Quran Kids/Chests/Setup Ten Question Chests")]
    public static void SetupTen()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var menu = All<JourneyMenuController>(scene).FirstOrDefault();
        var bank = AssetDatabase.LoadAssetAtPath<TextAsset>(BankPath);
        if (!menu || !bank || !JourneyChestQuestionBank.TryLoad(bank, out _))
        { Debug.LogError("Open the gameplay scene and check the question bank first."); return; }
        var existing = All<JourneyChestQuiz>(scene).OrderBy(c => c.chestNumber).ToList();
        var template = existing.FirstOrDefault();
        if (!template)
        {
            var candidate = All<Transform>(scene).FirstOrDefault(t => t.name == "Question Chest" || t.name == "Animated PBR Chest _Wood_Demo");
            if (candidate) template = Undo.AddComponent<JourneyChestQuiz>(candidate.gameObject);
        }
        if (!template || !template.GetComponentInChildren<Animator>(true))
        { Debug.LogError("Keep your Question Chest in the scene before setup."); return; }
        if (existing.Count > 10)
        { Debug.LogError("More than ten chests exist. Remove unwanted duplicates first; setup will not delete them."); return; }
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup ten question chests");
        var controller = BuildController();
        var panel = All<JourneyChestPanel>(scene).FirstOrDefault();
        if (!panel) panel = BuildPanel(scene);
        if (!panel.IsConfigured) throw new InvalidOperationException("Complete the references on Question Chest UI first.");
        if (!existing.Contains(template)) existing.Add(template);
        Vector3 origin = template.transform.position;
        while (existing.Count < 10)
        {
            int number = existing.Count;
            var clone = Object.Instantiate(template.gameObject, template.transform.parent);
            Undo.RegisterCreatedObjectUndo(clone, "Create Question Chest");
            Vector3 offset = Quaternion.Euler(0, number * 137.5f, 0) * Vector3.forward * (18f + number * 7f);
            clone.transform.position = Ground(origin + offset, scene);
            existing.Add(clone.GetComponent<JourneyChestQuiz>());
        }
        var player = All<GameCreator.Runtime.Characters.Character>(scene).FirstOrDefault(c => c.IsPlayer);
        for (int i = 0; i < existing.Count; i++)
        {
            var chest = existing[i];
            Undo.RecordObject(chest, "Configure Question Chest");
            Undo.RecordObject(chest.gameObject, "Name Question Chest");
            chest.gameObject.name = "Question Chest " + (i + 1).ToString("00");
            chest.chestNumber = i + 1; chest.menu = menu; chest.player = player ? player.transform : null;
            chest.quizPanel = panel; chest.questionBank = bank;
            ConfigureChest(chest, controller);
            PrefabUtility.RecordPrefabInstancePropertyModifications(chest);
            PrefabUtility.RecordPrefabInstancePropertyModifications(chest.gameObject);
            EditorUtility.SetDirty(chest);
        }
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets(); Undo.CollapseUndoOperations(undo);
        Selection.activeGameObject = panel.gameObject;
        Debug.Log("Ten chests configured. Edit Question Chest UI/Panel, adjust chest positions, then SAVE THE SCENE. Rerunning preserves existing positions and UI layout.");
    }
    private static Vector3 Ground(Vector3 position, Scene scene)
    {
        foreach (var terrain in All<Terrain>(scene))
        {
            if (!terrain.terrainData || !terrain.gameObject.activeInHierarchy) continue;
            Vector3 local = position - terrain.transform.position, size = terrain.terrainData.size;
            if (local.x < 0 || local.z < 0 || local.x > size.x || local.z > size.z) continue;
            position.y = terrain.SampleHeight(position) + terrain.transform.position.y + 0.05f;
            return position;
        }
        Debug.LogWarning("No terrain under new chest at " + position + ". Adjust its position in the scene.");
        return position;
    }
    private static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Source + "Animation/Animated PBR Chest _" + name + ".anim");
    private static AnimatorController BuildController()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller) return controller;
        var start = Clip("Start"); var shake = Clip("Idle"); var opening = Clip("Opening_UnCommon");
        if (!start || !shake || !opening) throw new InvalidOperationException("Original chest animation clips are missing.");
        controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        var machine = controller.layers[0].stateMachine;
        var closed = machine.AddState("Closed"); closed.motion = opening; closed.speed = 0;
        machine.defaultState = closed;
        machine.AddState("Start").motion = start;
        machine.AddState("Shake").motion = shake;
        machine.AddState("Opening").motion = opening;
        // No automatic transitions; each complete clip is advanced by the runtime.
        EditorUtility.SetDirty(controller); return controller;
    }
    private static void ConfigureChest(JourneyChestQuiz chest, AnimatorController controller)
    {
        chest.chestAnimator = chest.GetComponentInChildren<Animator>(true);
        Undo.RecordObject(chest.chestAnimator, "Configure chest animation");
        chest.chestAnimator.runtimeAnimatorController = controller;
        chest.chestAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        chest.chestAnimator.applyRootMotion = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(chest.chestAnimator);
        RepairEffects(chest);
        var box = chest.GetComponent<BoxCollider>();
        if (!chest.GetComponentsInChildren<Collider>(true).Any(c => !c.isTrigger)) box = Undo.AddComponent<BoxCollider>(chest.gameObject);
        if (box && box.center == Vector3.zero && box.size == Vector3.one)
        {
            Undo.RecordObject(box, "Fit chest collider"); box.center = Vector3.up; box.size = new Vector3(3, 2, 2);
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
        }
    }
    // The wood prefab already contains FX. Older setup added a second root and
    // converted only that root, leaving the original opaque particles visible.
    private static GameObject[] EffectRoots(JourneyChestQuiz chest)
    {
        return chest.GetComponentsInChildren<Transform>(true)
            .Where(t => t != chest.transform &&
                (t.gameObject == chest.lightFx || t.name == "Chest Light FX" ||
                 t.name.StartsWith("Animated PBR Chest _Fx_D", StringComparison.Ordinal) ||
                 (PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject) == t.gameObject &&
                  PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) == Source + "Fx/Animated PBR Chest _Fx_D.prefab")))
            .Select(t => t.gameObject).Distinct().ToArray();
    }
    private static void RepairEffects(JourneyChestQuiz chest)
    {
        var roots = EffectRoots(chest);
        if (!chest.lightFx || chest.lightFx == chest.gameObject || !chest.lightFx.transform.IsChildOf(chest.transform))
            chest.lightFx = roots.FirstOrDefault();
        if (!chest.lightFx)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "Fx/Animated PBR Chest _Fx_D.prefab");
            if (!prefab) throw new InvalidOperationException("Chest FX prefab is missing.");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, chest.transform);
            Undo.RegisterCreatedObjectUndo(go, "Create chest effects");
            go.name = "Chest Light FX"; chest.lightFx = go;
        }
        roots = EffectRoots(chest);
        foreach (var root in roots)
        {
            // Retain duplicate objects for Undo/prefab safety, but never play them.
            Undo.RecordObject(root, "Disable initial/duplicate chest effects");
            root.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            foreach (var particle in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                Undo.RecordObject(particle, "Disable chest particle auto-play");
                var main = particle.main; main.playOnAwake = false;
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                PrefabUtility.RecordPrefabInstancePropertyModifications(particle);
            }
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Undo.RecordObject(renderer, "Fix all chest glow renderers");
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = GlowMaterial(materials[i]);
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }
        EditorUtility.SetDirty(chest);
        PrefabUtility.RecordPrefabInstancePropertyModifications(chest);
    }
    [MenuItem("Quran Kids/Chests/Repair Chest FX and Rewards")]
    public static void RepairExisting()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var chests = All<JourneyChestQuiz>(scene);
        if (chests.Length == 0) { Debug.LogError("Open the scene containing Question Chests first."); return; }
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Repair chest effects and reward references");
        foreach (var chest in chests)
        {
            Undo.RecordObject(chest, "Repair chest FX reference");
            RepairEffects(chest);
        }
        foreach (var panel in All<JourneyChestPanel>(scene))
        {
            Undo.RecordObject(panel, "Connect chest rewards");
            if (!panel.scoreTarget) panel.scoreTarget = All<LightBrushPuzzle>(scene).FirstOrDefault();
            EditorUtility.SetDirty(panel);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
        }
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(undo);
        Debug.Log("Chest FX repaired. Assign the five AudioClips on Question Chest UI, save the scene, then test Play Mode.");
    }
    private static Material GlowMaterial(Material source)
    {
        if (!source) return null;
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(GlowPath);
        if (!shader) throw new InvalidOperationException("Chest glow shader is missing.");
        if (source.shader == shader)
        {
            Undo.RecordObject(source, "Repair glow render queue");
            source.renderQueue = 3000; EditorUtility.SetDirty(source); return source;
        }
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
        string path = "Assets/Game/Data/ChestGlow_" + guid + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material)
        {
            // Repair cached materials too if a later URP conversion changed them.
            Undo.RecordObject(material, "Repair cached chest glow shader");
            material.shader = shader; material.renderQueue = 3000;
            EditorUtility.SetDirty(material); return material;
        }
        material = new Material(shader) { name = source.name + " Chest Glow", renderQueue = 3000 };
        string slot = source.HasProperty("_BaseMap") && source.GetTexture("_BaseMap") ? "_BaseMap" : "_MainTex";
        if (source.HasProperty(slot))
        {
            material.SetTexture("_BaseMap", source.GetTexture(slot));
            material.SetTextureScale("_BaseMap", source.GetTextureScale(slot));
            material.SetTextureOffset("_BaseMap", source.GetTextureOffset(slot));
        }
        material.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
            source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
        AssetDatabase.CreateAsset(material, path); return material;
    }
    private static JourneyChestPanel BuildPanel(Scene scene)
    {
        var sourceStyle = All<JourneyLanguageTextStyle>(scene).FirstOrDefault(s => s.persian != null && s.arabic != null && s.persian.font && s.arabic.font);
        var font = All<RTLTextMeshPro>(scene).Select(t => t.font).FirstOrDefault(f => f);
        if (!font) font = All<TMP_Text>(scene).Select(t => t.font).FirstOrDefault(f => f);
        var root = new GameObject("Question Chest UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(JourneyChestPanel));
        Undo.RegisterCreatedObjectUndo(root, "Create editable chest UI");
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
        var ui = root.GetComponent<JourneyChestPanel>();
        var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        panel.transform.SetParent(root.transform, false);
        var rect = (RectTransform)panel.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.09f, 0.97f);
        ui.panel = panel; ui.group = panel.GetComponent<CanvasGroup>();
        ui.titleText = Label("Title", panel.transform, new Vector2(0, 405), new Vector2(1350, 80), "صندوق سؤال", font, sourceStyle);
        ui.questionText = Label("Question", panel.transform, new Vector2(0, 260), new Vector2(1500, 190), "متن سؤال", font, sourceStyle);
        ui.progressText = Label("Progress", panel.transform, new Vector2(-450, -400), new Vector2(400, 60), "1 / 10", font, sourceStyle);
        ui.scoreText = Label("Score", panel.transform, new Vector2(450, -400), new Vector2(400, 60), "امتیاز: 0", font, sourceStyle);
        ui.answerButtons = new Button[4];
        for (int i = 0; i < 4; i++)
        {
            var button = JourneyProgressSetup.MakeButton("Answer " + (i + 1), panel.transform,
                new Vector2(0, 90 - i * 120), new Vector2(1450, 100), "گزینه " + (i + 1), font);
            button.gameObject.GetComponent<Image>().color = new Color(0.12f, 0.25f, 0.42f, 1);
            ConfigureText(button.GetComponentInChildren<TMP_Text>(), sourceStyle); ui.answerButtons[i] = button;
        }
        panel.SetActive(false); EditorUtility.SetDirty(ui); return ui;
    }
    private static TMP_Text Label(string name, Transform parent, Vector2 position, Vector2 size, string value,
        TMP_FontAsset font, JourneyLanguageTextStyle source)
    {
        var text = JourneyProgressSetup.MakeLabel(name, parent, position, size, value, font);
        ConfigureText(text, source); return text;
    }
    private static void ConfigureText(TMP_Text text, JourneyLanguageTextStyle source)
    {
        text.enableAutoSizing = true; text.fontSize = 38; text.fontSizeMin = 22; text.fontSizeMax = 38; text.color = Color.white;
        var style = text.gameObject.AddComponent<JourneyLanguageTextStyle>(); style.target = text;
        if (source)
        {
            style.persian.font = source.persian.font;
            style.english.font = source.english != null ? source.english.font : null;
            style.arabic.font = source.arabic.font;
        }
    }
    [MenuItem("Quran Kids/Chests/Configure Selected Chest")]
    private static void ConfigureSelected()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !Selection.activeGameObject) return;
        var go = Selection.activeGameObject;
        if (!go.scene.IsValid() || !go.GetComponentInChildren<Animator>(true)) return;
        var chest = go.GetComponent<JourneyChestQuiz>() ?? Undo.AddComponent<JourneyChestQuiz>(go);
        ConfigureChest(chest, BuildController());
        chest.questionBank = AssetDatabase.LoadAssetAtPath<TextAsset>(BankPath);
        chest.quizPanel = All<JourneyChestPanel>(go.scene).FirstOrDefault();
        PrefabUtility.RecordPrefabInstancePropertyModifications(chest);
        EditorSceneManager.MarkSceneDirty(go.scene); AssetDatabase.SaveAssets();
    }
    [MenuItem("Quran Kids/Chests/Validate Question Chests")]
    private static void ValidateChests()
    {
        var scene = SceneManager.GetActiveScene(); var chests = All<JourneyChestQuiz>(scene);
        var errors = new System.Collections.Generic.List<string>();
        if (!chests.Select(c => c.chestNumber).OrderBy(n => n).SequenceEqual(Enumerable.Range(1, 10)))
            errors.Add("Expected ten chests with unique numbers 1 through 10.");
        var panels = All<JourneyChestPanel>(scene);
        if (panels.Length != 1 || !panels[0].IsConfigured) errors.Add("Expected one fully configured Question Chest UI.");
        foreach (var chest in chests)
        {
            if (!chest.questionBank || !JourneyChestQuestionBank.TryLoad(chest.questionBank, out _)) errors.Add(chest.name + ": invalid question bank.");
            if (!chest.player || !chest.menu || !chest.quizPanel || !chest.lightFx) errors.Add(chest.name + ": missing references.");
            if (chest.lightFx && chest.lightFx.activeSelf) errors.Add(chest.name + ": FX must start inactive.");
            var controller = chest.chestAnimator ? chest.chestAnimator.runtimeAnimatorController as AnimatorController : null;
            if (!controller || controller.layers.Length == 0) { errors.Add(chest.name + ": missing controller."); continue; }
            var machine = controller.layers[0].stateMachine;
            if (!machine.defaultState || machine.defaultState.name != "Closed" || machine.defaultState.speed != 0)
                errors.Add(chest.name + ": default state must be the frozen Closed pose.");
            foreach (string stateName in new[] { "Closed", "Start", "Shake", "Opening" })
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName);
                if (!state || !state.motion || state.transitions.Length != 0) errors.Add(chest.name + ": invalid state " + stateName);
            }
            foreach (var root in EffectRoots(chest))
            {
                if (root.activeSelf) errors.Add(chest.name + ": FX root must start inactive: " + root.name);
                foreach (var particle in root.GetComponentsInChildren<ParticleSystem>(true))
                    if (particle.main.playOnAwake) errors.Add(chest.name + ": particle auto-play is enabled.");
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        if (!material || material.shader != AssetDatabase.LoadAssetAtPath<Shader>(GlowPath) || !material.GetTexture("_BaseMap"))
                            errors.Add(chest.name + ": invalid chest glow material.");
            }
        }
        if (errors.Count == 0) Debug.Log("Question Chests: authoring checks passed. Test Play Mode and an Android build next.");
        else Debug.LogError(string.Join("\n", errors));
    }
}
#endif
