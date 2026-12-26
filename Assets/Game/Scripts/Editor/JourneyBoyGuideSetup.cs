#if UNITY_EDITOR
using System.Linq;
using GameCreator.Runtime.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyBoyGuideSetup
{
    [MenuItem("Quran Kids/NPCs/Setup Boy Guide")]
    public static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != "First Grade of Elementary School")
        { Debug.LogError("Open First Grade of Elementary School first."); return; }
        // The prefab also contains a skinned mesh child named Boy. Only the
        // actual NPC root has the Animator and exact expected animation states.
        var animators=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Animator>(true))
            .Where(a=>a.name=="Boy" && !a.GetComponentInParent<Character>(true) && HasExpectedStates(a)).ToArray();
        Animator actor = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<Animator>() : null;
        if (!actor || !animators.Contains(actor)) actor = animators.Length==1?animators[0]:null;
        if (!actor)
        { Debug.LogError("Select the actual Boy NPC root in Hierarchy and run Setup Boy Guide again."); return; }
        var player=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Character>(true)).FirstOrDefault(c=>c.IsPlayer);
        var menu=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<JourneyMenuController>(true)).FirstOrDefault();
        if (!player || !menu) { Debug.LogError("Player/Menu references not found."); return; }

        Undo.IncrementCurrentGroup(); int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup Boy NPC guide");
        var guide=actor.GetComponent<JourneyBoyGuide>();
        bool created=!guide;
        if (!guide) guide=Undo.AddComponent<JourneyBoyGuide>(actor.gameObject);
        Undo.RecordObjects(new UnityEngine.Object[]{guide,actor},"Assign Boy guide references");
        guide.player=player.transform; guide.menu=menu; guide.boyAnimator=actor;
        if (created) guide.movementMultiplier=1.70f;
        // Preserve the user's current Transform/Scale and the shared controller.
        actor.applyRootMotion=false;
        actor.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        var audio=guide.voiceSource?guide.voiceSource:actor.GetComponent<AudioSource>();
        if (!audio) audio=Undo.AddComponent<AudioSource>(actor.gameObject);
        Undo.RecordObject(audio,"Configure Boy voice source");
        audio.playOnAwake=false; audio.loop=false; audio.spatialBlend=0;
        guide.voiceSource=audio;
        var collider=actor.GetComponent<CapsuleCollider>();
        if (!collider)
        {
            collider=Undo.AddComponent<CapsuleCollider>(actor.gameObject);
            collider.direction=1; collider.radius=.40f; collider.height=1.5f;
            collider.center=new Vector3(0f,.75f,0f); collider.isTrigger=true;
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
        PrefabUtility.RecordPrefabInstancePropertyModifications(guide);
        PrefabUtility.RecordPrefabInstancePropertyModifications(audio);
        EditorUtility.SetDirty(guide);
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject=actor.gameObject;
        Debug.Log("Boy guide ready. Assign Persian Voice, English Voice, Arabic Voice under the new Journey Boy Guide component. Save scene.",guide);
    }

    private static bool HasExpectedStates(Animator animator)
    {
        RuntimeAnimatorController c=animator.runtimeAnimatorController;
        while (c is AnimatorOverrideController over) c=over.runtimeAnimatorController;
        if (!(c is AnimatorController controller) || controller.layers.Length==0) return false;
        var names=controller.layers[0].stateMachine.states.Select(s=>s.state.name).ToArray();
        return new[]{"Idle","Idle 2","Walk 1","Slow Run","Jump"}.All(n=>names.Contains(n));
    }
}
#endif
