#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class JourneyChestSetup
{
    const string Controller = "Assets/Animated PBR Chest Demo/Animation/Animated PBR Chest _Demo.controller";
    const string Fx = "Assets/Animated PBR Chest Demo/Fx/Animated PBR Chest _Fx_D.prefab";

    [MenuItem("Quran Kids/Chests/Configure Selected Chest")]
    static void Configure()
    {
        var root = Selection.activeGameObject;
        if (!root) { Debug.LogError("Select Animated PBR Chest _Wood_Demo."); return; }
        var animator = root.GetComponentInChildren<Animator>(true);
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Controller);
        if (!animator || !controller) { Debug.LogError("Chest Animator or controller is missing."); return; }
        animator.runtimeAnimatorController = controller;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var quiz = root.GetComponent<JourneyChestQuiz>() ?? Undo.AddComponent<JourneyChestQuiz>(root);
        quiz.chestAnimator = animator;
        var fx = root.transform.Find("Chest Light FX");
        if (!fx)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Fx);
            if (prefab) { var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform); go.name = "Chest Light FX"; go.SetActive(false); fx = go.transform; }
        }
        if (fx) quiz.lightFx = fx.gameObject;
        if (!root.GetComponentInChildren<Collider>(true)) root.AddComponent<BoxCollider>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) Convert(m);
        EditorUtility.SetDirty(quiz); AssetDatabase.SaveAssets(); UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
    }

    [MenuItem("Quran Kids/Chests/Convert Chest Materials To URP")]
    static void ConvertAll() { foreach (var g in AssetDatabase.FindAssets("t:Material", new[]{"Assets/Animated PBR Chest Demo"})) Convert(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))); AssetDatabase.SaveAssets(); }

    static void Convert(Material m)
    {
        if (!m) return; var shader = Shader.Find("Universal Render Pipeline/Lit"); if (!shader) return;
        var main = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        var color = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        var normal = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
        var metal = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
        m.shader = shader; if (main) m.SetTexture("_BaseMap", main); m.SetColor("_BaseColor", color);
        if (normal) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
        if (metal) { m.SetTexture("_MetallicGlossMap", metal); m.EnableKeyword("_METALLICGLOSSMAP"); }
        EditorUtility.SetDirty(m);
    }
}
#endif
