#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class JourneyTreestorSetup
{
    private const string ModelPath = "Assets/Packages/Monsters/Monsters Pack 04/Meshes/02_Treestor_M.fbx";
    private const string Folder = "Assets/Game/Animations/Combat/Generated";
    private const string ControllerPath = Folder + "/Treestor_Guard.controller";
    private const string Command = "Quran Kids/Enemies/Create Treestor Guard";
    private const string Label = "Create Treestor Guard";

    [MenuItem(Command, true)]
    private static bool CanCreate() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(Command)]
    private static void Create()
    {
        Scene scene = SceneManager.GetActiveScene();
        var combat = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<JourneyPlayerCombat>(true)).FirstOrDefault();
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!combat || !asset)
        {
            Debug.LogError("Treestor needs a scene with JourneyPlayerCombat and the Monsters Pack 04 Treestor model.");
            return;
        }
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        Vector3 wanted = Selection.activeTransform && Selection.activeTransform.gameObject.scene == scene
            ? Selection.activeTransform.position : SceneView.lastActiveSceneView
            ? SceneView.lastActiveSceneView.pivot : combat.transform.position + Vector3.forward * 12f;
        bool placed = NavMesh.SamplePosition(wanted, out var ground, 8f, filter);
        Vector3 home = placed ? ground.position : wanted;

        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(Label);
        GameObject group = null;
        try
        {
            var controller = Controller();
            group = new GameObject("Treestor Guard Group");
            SceneManager.MoveGameObjectToScene(group, scene);
            GameObjectUtility.EnsureUniqueNameForSibling(group);
            var guard = Child(group.transform, "Treestor Guard").gameObject;
            var model = Object.Instantiate(asset, guard.transform, false);
            model.name = "Treestor";
            // Unity's missing-component placeholder can pass a C# null-coalescing check.
            if (!model.TryGetComponent<Animator>(out var animator) || !animator)
                animator = model.AddComponent<Animator>();
            if (!animator)
                throw new InvalidOperationException("Could not attach Animator to the Treestor model root.");
            animator.enabled = true;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var bones = model.GetComponentsInChildren<Transform>(true);
            Transform Bone(string suffix) => bones.First(b => b.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            Transform wrist = Bone("Wrist_R"), tip = Bone("MiddleFinger4_R");
            FitModel(model, controller, tip);
            animator.runtimeAnimatorController = controller;

            var agent = guard.AddComponent<NavMeshAgent>();
            agent.radius = .39f;
            agent.height = 2.05f;
            agent.acceleration = 10f;
            agent.angularSpeed = 420f;
            agent.stoppingDistance = .1f;
            var body = guard.AddComponent<CapsuleCollider>();
            body.height = agent.height;
            body.radius = agent.radius;
            body.center = Vector3.up * (agent.height * .5f);
            var rb = guard.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var enemy = guard.AddComponent<JourneySkeletonEnemy>();
            enemy.playerCombat = combat;
            enemy.modelAnimator = animator;
            enemy.bladeBase = wrist;
            enemy.bladeTip = tip;
            enemy.bladeRadius = .19f;
            enemy.checkWholeSwing = false;
            enemy.attackHitTime = .32f;
            enemy.attackHitEnd = .70f;
            enemy.hitHeight = 1f;
            enemy.attackDamage = 8;
            enemy.attackRange = 1.35f;
            enemy.attackCooldown = 1.6f;
            enemy.useDistanceDetection = true;
            enemy.detectionDistance = 8f;
            enemy.loseTargetDistance = 14f;
            enemy.sleepDistance = 50f;
            enemy.patrolSpeed = 1.35f;
            enemy.chaseSpeed = 3.1f;
            enemy.effectsSource = guard.AddComponent<AudioSource>();
            enemy.effectsSource.playOnAwake = false;
            enemy.effectsSource.spatialBlend = 1f;
            enemy.effectsSource.maxDistance = 35f;

            group.transform.position = home;
            Transform route = Child(group.transform, "Patrol Route");
            enemy.patrolPoints = new Transform[3];
            bool valid = placed;
            for (int i = 0; i < 3; i++)
            {
                Transform point = Child(route, "Point " + (i + 1));
                enemy.patrolPoints[i] = point;
                if (i == 0) continue;
                Vector3 offset = (i == 1 ? Vector3.forward : Vector3.right) * 4f;
                point.position = home + offset;
                if (placed && TryPoint(enemy.patrolPoints, i, home, offset, filter, out var position))
                    point.position = position;
                else valid = false;
            }
            Undo.RegisterCreatedObjectUndo(group, Label);
            Undo.CollapseUndoOperations(undo);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = group;
            if (!valid) Debug.LogWarning("Treestor: move the group and its three points onto a connected baked NavMesh. Use Snap Enemy and Patrol Points to NavMesh on Treestor Guard.", guard);
        }
        catch (Exception ex)
        {
            if (group) Object.DestroyImmediate(group);
            Debug.LogException(ex);
        }
    }

    private static Transform Child(Transform parent, string name)
    {
        var item = new GameObject(name).transform;
        item.SetParent(parent, false);
        return item;
    }

    private static bool TryPoint(Transform[] points, int index, Vector3 home, Vector3 offset,
        NavMeshQueryFilter filter, out Vector3 position)
    {
        var path = new NavMeshPath();
        bool Connected(Vector3 a, Vector3 b) =>
            NavMesh.CalculatePath(a, b, filter, path) && path.status == NavMeshPathStatus.PathComplete;
        for (int i = 0; i < 16; i++)
        {
            Vector3 candidate = home + Quaternion.Euler(0, i * 45f, 0) * offset * (i < 8 ? 1f : .6f);
            if (!NavMesh.SamplePosition(candidate, out var hit, 1.2f, filter)) continue;
            if (Vector3.Distance(hit.position, home) < 1.5f ||
                Vector3.Distance(hit.position, points[index - 1].position) < 1.5f) continue;
            if (!Connected(points[index - 1].position, hit.position) || !Connected(hit.position, home)) continue;
            position = hit.position;
            return true;
        }
        position = home + offset;
        return false;
    }

    private static void FitModel(GameObject model, AnimatorController controller, Transform tip)
    {
        var clips = controller.animationClips;
        var attack = clips.First(c => c.name == "Treestor_Attack");
        var idle = clips.First(c => c.name == "Treestor_Idle");
        // Correct FBX forward-axis differences using the fully extended right fist.
        attack.SampleAnimation(model, attack.length * (17f / 36f));
        bool reversed = tip.position.z < model.transform.position.z;
        idle.SampleAnimation(model, 0f);
        if (reversed) model.transform.Rotate(Vector3.up, 180f, Space.World);
        var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var baked = new Mesh();
        try
        {
            skin.BakeMesh(baked);
            float low = float.MaxValue, high = float.MinValue;
            foreach (Vector3 v in baked.vertices)
            {
                float y = skin.transform.TransformPoint(v).y;
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }
            if (high - low < .001f) throw new InvalidOperationException("Cannot measure Treestor mesh.");
            float scale = 2.05f / (high - low);
            model.transform.localScale *= scale;
            model.transform.localPosition = Vector3.down * (low * scale);
        }
        finally { Object.DestroyImmediate(baked); }
    }

    private static AnimatorController Controller()
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (existing) return existing;
        var clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToArray();
        string[] names = { "Idle", "Walk", "Run", "Attack", "Death" };
        var sources = names.Select(n => clips.First(c => c.name == (n == "Attack" ? "AttackRight" : n) + "_Tree_M")).ToArray();
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        if (!controller) throw new InvalidOperationException("Could not create " + ControllerPath);
        try
        {
            var machine = controller.layers[0].stateMachine;
            for (int i = 0; i < names.Length; i++)
            {
                var clip = Object.Instantiate(sources[i]);
                clip.name = "Treestor_" + names[i];
                clip.hideFlags = HideFlags.None;
                AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = i < 3;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AssetDatabase.AddObjectToAsset(clip, controller);
                var state = machine.AddState(names[i], new Vector3(300, 70 + 65 * i, 0));
                state.motion = clip;
                if (i == 0) machine.defaultState = state;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }
        catch
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            throw;
        }
    }
}
#endif
