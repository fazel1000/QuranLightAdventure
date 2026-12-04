#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyBearGuideSetup
{
    private const string ControllerPath = "Assets/Game/Data/JourneyBearGuide.controller";
    private const string AnimationPath = "Assets/Forest Animals/Bear/3D/Animations/";
    private static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    [MenuItem("Quran Kids/Bear/Setup Matching Card Guide")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var packs = All<Transform>(scene).Where(t => t.name == "Matching Card Pack 1").ToArray();
        if (packs.Length != 1)
        { Debug.LogError("Open the gameplay scene with exactly one Matching Card Pack 1."); return; }
        var puzzles = packs[0].GetComponentsInChildren<CardGameManager>(true);
        if (puzzles.Length != 1)
        { Debug.LogError("Matching Card Pack 1 must contain one configured CardGameManager. Run matching-card setup first."); return; }
        var selected = Selection.activeGameObject;
        var animator = selected ? selected.GetComponentInParent<Animator>() : null;
        if (!animator && selected) animator = selected.GetComponentInChildren<Animator>(true);
        if (!animator || animator.gameObject.scene != scene ||
            !animator.name.Equals("Bear", StringComparison.OrdinalIgnoreCase))
            animator = All<Animator>(scene).Where(a => a.gameObject.activeInHierarchy &&
                    a.name.Equals("Bear", StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => (a.transform.position - packs[0].position).sqrMagnitude).FirstOrDefault();
        if (!animator)
        { Debug.LogError("Select the Bear beside Matching Card Pack 1, then run setup again."); return; }
        var character = All<GameCreator.Runtime.Characters.Character>(scene).FirstOrDefault(c => c.IsPlayer);
        var menu = All<JourneyMenuController>(scene).FirstOrDefault();
        if (!character || !menu) { Debug.LogError("The gameplay player or menu is missing from this scene."); return; }
        var sleep = Clip("Bear Misc.FBX", "Bear Sleep");
        var idle = Clip("Bear Idle.FBX", "Bear Idle");
        var talk = Clip("Bear Misc.FBX", "Bear Talk");
        if (!sleep || !idle || !talk) { Debug.LogError("The original Bear Sleep, Bear Idle or Bear Talk animation is missing."); return; }
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup matching-card bear guide");
        if (!AssetDatabase.IsValidFolder("Assets/Game/Data")) AssetDatabase.CreateFolder("Assets/Game", "Data");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (!controller)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var machine = controller.layers[0].stateMachine;
            var sleeping = machine.AddState("Sleep"); sleeping.motion = sleep;
            machine.defaultState = sleeping;
            machine.AddState("Idle").motion = idle;
            machine.AddState("Talk").motion = talk;
            EditorUtility.SetDirty(controller);
        }
        var bear = animator.gameObject;
        var guide = bear.GetComponent<JourneyBearGuide>() ?? Undo.AddComponent<JourneyBearGuide>(bear);
        Undo.RecordObject(guide, "Configure bear guide");
        Undo.RecordObject(animator, "Configure bear animations");
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.speed = 1f; animator.enabled = true;
        guide.bearAnimator = animator; guide.player = character.transform;
        guide.menu = menu; guide.matchingPuzzle = puzzles[0];
        if (!guide.voiceSource)
        {
            // A dedicated child avoids changing any existing animal sound source.
            var audio = new GameObject("Bear Guide Voice");
            Undo.RegisterCreatedObjectUndo(audio, "Create bear voice");
            audio.transform.SetParent(bear.transform, false);
            guide.voiceSource = Undo.AddComponent<AudioSource>(audio);
        }
        Undo.RecordObject(guide.voiceSource, "Configure bear voice");
        guide.voiceSource.playOnAwake = false; guide.voiceSource.loop = false;
        guide.voiceSource.spatialBlend = 0f;
        if (!bear.GetComponentsInChildren<Collider>(true).Any(c => c.enabled && !c.isTrigger))
        {
            // Fit to the rendered model in local coordinates; preserve user colliders on rerun.
            var renderers = bear.GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds(Vector3.zero, Vector3.zero); bool initialized = false;
            foreach (var renderer in renderers)
            {
                var b = renderer.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3(
                        (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var local = bear.transform.InverseTransformPoint(corner);
                    if (!initialized) { bounds = new Bounds(local, Vector3.zero); initialized = true; }
                    else bounds.Encapsulate(local);
                }
            }
            var collider = Undo.AddComponent<BoxCollider>(bear);
            collider.center = initialized ? bounds.center : Vector3.up;
            collider.size = initialized ? Vector3.Max(bounds.size, Vector3.one * 0.1f) : new Vector3(2f, 2f, 2f);
        }
        foreach (var obj in new UnityEngine.Object[] { guide, animator, guide.voiceSource })
        { EditorUtility.SetDirty(obj); PrefabUtility.RecordPrefabInstancePropertyModifications(obj); }
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets(); Undo.CollapseUndoOperations(undo);
        Selection.activeGameObject = bear;
        Debug.Log("Bear configured for Matching Card Pack 1. Assign nine voice clips in Journey Bear Guide, save the scene, then test Play Mode.", guide);
    }
    private static AnimationClip Clip(string file, string name) => AssetDatabase.LoadAllAssetsAtPath(AnimationPath + file)
        .OfType<AnimationClip>().FirstOrDefault(clip => clip.name == name);
}
#endif
