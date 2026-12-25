#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyRevivalSetup
{
    private const string SceneName = "First Grade of Elementary School";
    private const string SourcePath = "Assets/Plugins/RootMotion/Shared Demo Assets/Humanoid Animations/Die Backwards.fbx";
    private const string ClipPath = "Assets/Game/Animations/Combat/Generated/JourneyRevivalFall.anim";

    [MenuItem("Quran Kids/Player/Install Cinematic Revival and Chest Contrast")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        if (scene.name != SceneName) { Debug.LogError("Open " + SceneName + " first."); return; }

        var combat = All<JourneyPlayerCombat>(scene).FirstOrDefault();
        if (!combat) { Debug.LogError("Player combat component not found."); return; }
        var controllers = new HashSet<AnimatorController>();
        if (combat.playerAnimator) AddController(controllers, combat.playerAnimator.runtimeAnimatorController);
        if (combat.player && combat.player.Animim.Animator) AddController(controllers, combat.player.Animim.Animator.runtimeAnimatorController);
        foreach (var binding in All<JourneyPlayerModelBindings>(scene))
            AddController(controllers, binding.gameplayController);
        if (controllers.Count == 0) { Debug.LogError("No player gameplay AnimatorController found."); return; }

        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        if (!clip)
        {
            var source = AssetDatabase.LoadAllAssetsAtPath(SourcePath).OfType<AnimationClip>()
                .FirstOrDefault(c => c.isHumanMotion && !c.legacy && c.name == "Die Backwards");
            if (!source) { Debug.LogError("Missing humanoid Die Backwards clip at " + SourcePath); return; }
            clip = UnityEngine.Object.Instantiate(source);
            clip.name = "Journey Revival Fall";
            AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlendPositionXZ = settings.loopBlendPositionY = settings.loopBlendOrientation = true;
            settings.keepOriginalPositionXZ = settings.keepOriginalPositionY = settings.keepOriginalOrientation = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, ClipPath);
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Install cinematic revival and chest contrast");
        foreach (var controller in controllers)
        {
            int layerIndex = Array.FindIndex(controller.layers, x => x.name == JourneyPlayerCombat.RevivalLayer);
            Undo.RegisterCompleteObjectUndo(controller, "Add full-body revival layer");
            if (layerIndex < 0)
            {
                controller.AddLayer(JourneyPlayerCombat.RevivalLayer);
                layerIndex = controller.layers.Length - 1;
            }
            var layers = controller.layers;
            var layer = layers[layerIndex];
            layer.blendingMode = AnimatorLayerBlendingMode.Override;
            layer.defaultWeight = 0f;
            layer.avatarMask = null;
            var sm = layer.stateMachine;
            Undo.RegisterCompleteObjectUndo(sm, "Set revival animation states");
            var fall = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Fall");
            if (!fall) fall = sm.AddState("Fall");
            Undo.RecordObject(fall, "Configure sampleable fall animation");
            fall.motion = clip;
            fall.speed = 0f; // Code samples forward on death, backwards when getting up.
            fall.speedParameterActive = false;
            fall.writeDefaultValues = false;
            sm.defaultState = fall;
            layers[layerIndex] = layer;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);
        }

        // Existing layout/art/sounds are not recreated; all ten chests share
        // one panel. Runtime also neutralizes font materials after localization.
        foreach (var quiz in All<JourneyChestPanel>(scene))
        {
            if (!quiz.GetComponent<JourneyChestCartoonView>()) continue;
            Set(quiz.titleText, JourneyChestCartoonView.HeaderInk);
            Set(quiz.questionText, JourneyChestCartoonView.Ink);
            Set(quiz.progressText, JourneyChestCartoonView.Ink);
            Set(quiz.scoreText, JourneyChestCartoonView.Ink);
            if (quiz.answerButtons != null)
                foreach (var button in quiz.answerButtons)
                    if (button) Set(button.GetComponentInChildren<TMP_Text>(true), JourneyChestCartoonView.Ink);
            var view = quiz.GetComponent<JourneyChestCartoonView>();
            Set(view.resultCaption, JourneyChestCartoonView.Ink);
            Set(view.feedbackText, JourneyChestCartoonView.PositiveInk);
        }
        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = combat.gameObject;
        Debug.Log("Cinematic revival installed on " + controllers.Count + " gameplay controller(s); chest contrast applied. Save scene.", combat);
    }

    private static void AddController(HashSet<AnimatorController> controllers, RuntimeAnimatorController candidate)
    {
        while (candidate is AnimatorOverrideController over) candidate = over.runtimeAnimatorController;
        if (candidate is AnimatorController controller) controllers.Add(controller);
    }

    private static void Set(TMP_Text text, Color color)
    {
        if (!text) return;
        Undo.RecordObject(text, "Improve chest text contrast");
        JourneyChestCartoonView.StyleText(text, color);
        EditorUtility.SetDirty(text);
        PrefabUtility.RecordPrefabInstancePropertyModifications(text);
    }

    private static IEnumerable<T> All<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));
}
#endif
