#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyRabbitGuideSetup
{
    private const string DataPath = "Assets/Game/Data";
    private const string ControllerPath = DataPath + "/JourneyRabbitGuide.controller";
    private const string SuccessPath = DataPath + "/JourneyRabbitSuccessLoop.anim";
    private const string AnimationPath = "Assets/Forest Animals/Rabbit/3D/Animations/";
    private static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    [MenuItem("Quran Kids/Rabbit/Setup First Recording Guide")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var selected = Selection.activeGameObject;
        // Use the selected rabbit's scene, including when another scene is active.
        var scene = selected && selected.scene.IsValid() && selected.scene.isLoaded
            ? selected.scene : SceneManager.GetActiveScene();
        var animator = selected ? selected.GetComponentInParent<Animator>() : null;
        if (!animator && selected) animator = selected.GetComponentInChildren<Animator>(true);
        if (!IsRabbit(animator) || animator.gameObject.scene != scene)
        {
            var rabbits = All<Animator>(scene).Where(a => a.gameObject.activeInHierarchy && IsRabbit(a)).ToArray();
            if (rabbits.Length != 1)
            { Debug.LogError("Select the Rabbit beside the first Bismillah board in the Hierarchy, then run setup again."); return; }
            animator = rabbits[0];
        }
        // Prefabs can contain several transforms named ButtonsBoard. Identify the
        // enabled voice component by its verse asset, never by the object's name.
        var candidates = All<JourneyVoiceBoard>(scene).Where(IsBismillahBoard).ToArray();
        if (candidates.Length == 0)
        { Debug.LogError("No enabled JourneyVoiceBoard for Ikhlas 112, verse 1 (Bismillah) was found in the rabbit's scene. Check the first board's Surah and Verse Number.", animator); return; }
        var existingGuide = animator.GetComponent<JourneyRabbitGuide>();
        var board = existingGuide && candidates.Contains(existingGuide.firstBoard) ? existingGuide.firstBoard : null;
        if (!board)
        {
            var active = candidates.Where(b => b.gameObject.activeInHierarchy).ToArray();
            var pool = active.Length > 0 ? active : candidates;
            board = pool.OrderBy(b => (BoardPosition(b) - animator.transform.position).sqrMagnitude).First();
            if (pool.Length > 1)
                Debug.LogWarning("Several Bismillah boards exist. Using the nearest to the selected Rabbit: " + board.name +
                    ". Check First Board on Journey Rabbit Guide after setup.", board);
        }
        var config = new SerializedObject(board);
        var service = config.FindProperty("voiceService").objectReferenceValue as JourneyVerseVoicePanel;
        var services = All<JourneyVerseVoicePanel>(scene);
        if (!service && services.Length == 1) service = services[0];
        var character = All<GameCreator.Runtime.Characters.Character>(scene).FirstOrDefault(c => c.IsPlayer);
        var menu = All<JourneyMenuController>(scene).FirstOrDefault();
        if (!service || !character || !menu)
        { Debug.LogError("Assign the first board's voice service and keep the player/menu in this scene."); return; }
        var sleep = Clip("Rabbit Misc.FBX", "Rabbit Sleep");
        var idle = Clip("Rabbit Idle.FBX", "Rabbit Idle");
        var talk = Clip("Rabbit Misc.FBX", "Rabbit Talk");
        var success = Clip("Rabbit Misc.FBX", "Rabbit Success");
        if (!sleep || !idle || !talk || !success) { Debug.LogError("The original rabbit animation clips are missing."); return; }
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup first-recording rabbit guide");
        if (!AssetDatabase.IsValidFolder(DataPath)) AssetDatabase.CreateFolder("Assets/Game", "Data");
        var successLoop = AssetDatabase.LoadAssetAtPath<AnimationClip>(SuccessPath);
        if (!successLoop)
        {
            successLoop = UnityEngine.Object.Instantiate(success); successLoop.name = "Journey Rabbit Success Loop";
            AssetDatabase.CreateAsset(successLoop, SuccessPath);
        }
        Undo.RecordObject(successLoop, "Configure rabbit success loop");
        var settings = AnimationUtility.GetAnimationClipSettings(successLoop);
        settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(successLoop, settings);
        EditorUtility.SetDirty(successLoop);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        var machine = controller.layers[0].stateMachine;
        Undo.RecordObject(machine, "Configure rabbit states");
        machine.defaultState = State(machine, "Sleep", sleep);
        State(machine, "Idle", idle); State(machine, "Talk", talk); State(machine, "Success", successLoop);
        EditorUtility.SetDirty(machine); EditorUtility.SetDirty(controller);
        var rabbit = animator.gameObject;
        var guide = rabbit.GetComponent<JourneyRabbitGuide>() ?? Undo.AddComponent<JourneyRabbitGuide>(rabbit);
        Undo.RecordObject(guide, "Configure rabbit guide");
        Undo.RecordObject(animator, "Configure rabbit animation");
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false; animator.keepAnimatorStateOnDisable = true;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.speed = 1f; animator.enabled = true;
        guide.rabbitAnimator = animator; guide.player = character.transform; guide.menu = menu;
        guide.firstBoard = board; guide.voiceService = service;
        if (!guide.voiceSource)
        {
            var audio = new GameObject("Rabbit Guide Voice");
            Undo.RegisterCreatedObjectUndo(audio, "Create rabbit voice"); audio.transform.SetParent(rabbit.transform, false);
            guide.voiceSource = Undo.AddComponent<AudioSource>(audio);
        }
        Undo.RecordObject(guide.voiceSource, "Configure rabbit voice");
        guide.voiceSource.playOnAwake = false; guide.voiceSource.loop = false; guide.voiceSource.spatialBlend = 0f;
        // Preserve the user's six AudioClips, timing fields, model position, and saved progress on rerun.
        foreach (var obj in new UnityEngine.Object[] { guide, animator, guide.voiceSource })
        { EditorUtility.SetDirty(obj); PrefabUtility.RecordPrefabInstancePropertyModifications(obj); }
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(undo);
        Selection.activeGameObject = rabbit;
        Debug.Log("Rabbit ready. Assign Welcome and First Recording Praise clips for Persian/English/Arabic, then save the scene. Progress persists between runs.", guide);
    }
    private static bool IsRabbit(Animator animator)
    {
        if (!animator) return false;
        if (animator.GetComponent<JourneyRabbitGuide>()) return true;
        // Avatar identity also supports renamed rabbit instances.
        return animator.name.IndexOf("Rabbit", StringComparison.OrdinalIgnoreCase) >= 0 ||
            (animator.avatar && animator.avatar.name.IndexOf("Rabbit", StringComparison.OrdinalIgnoreCase) >= 0);
    }
    private static bool IsBismillahBoard(JourneyVoiceBoard board)
    {
        if (!board || !board.enabled || board.VerseNumber != 1) return false;
        var config = new SerializedObject(board);
        var surah = config.FindProperty("surah").objectReferenceValue as JourneySurahDefinition;
        var legacy = config.FindProperty("verse").objectReferenceValue as JourneyVerseDefinition;
        return (surah ? surah.surahNumber : legacy ? legacy.surahNumber : 0) == 112;
    }
    private static Vector3 BoardPosition(JourneyVoiceBoard board)
    {
        var config = new SerializedObject(board);
        var visual = config.FindProperty("recordVisual").objectReferenceValue as Transform;
        return visual ? visual.position : board.transform.position;
    }
    private static AnimatorState State(AnimatorStateMachine machine, string name, AnimationClip clip)
    {
        var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
        if (!state) state = machine.AddState(name);
        Undo.RecordObject(state, "Configure rabbit " + name); state.motion = clip; state.speed = 1f;
        foreach (var transition in state.transitions.ToArray()) state.RemoveTransition(transition);
        EditorUtility.SetDirty(state); return state;
    }
    private static AnimationClip Clip(string file, string name) => AssetDatabase.LoadAllAssetsAtPath(AnimationPath + file)
        .OfType<AnimationClip>().FirstOrDefault(clip => clip.name == name);

    [MenuItem("Quran Kids/Rabbit/Reset Intro Progress For Testing")]
    public static void ResetProgress()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Exit Play Mode before resetting rabbit progress."); return; }
        PlayerPrefs.DeleteKey(JourneyRabbitGuide.WelcomeKey);
        PlayerPrefs.DeleteKey(JourneyRabbitGuide.RecordingKey);
        PlayerPrefs.DeleteKey(JourneyRabbitGuide.PraiseKey);
        PlayerPrefs.Save(); Debug.Log("Only rabbit introduction progress was reset. Next Play starts the introduction again.");
    }
}
#endif
