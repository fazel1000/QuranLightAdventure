using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class JourneyGirlWardrobeSetup
{
    private const string Kit = "Assets/3d Objects/Modular Girl Avatar Kit";
    private const string Output = "Assets/Game/Characters/JourneyGirl";
    private const string PrefabPath = Output + "/JourneyGirl.prefab";

    [MenuItem("Tools/Journey of Light/Set Up Girl Wardrobe")]
    private static void Setup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = SceneManager.GetActiveScene();
        var room = Object.FindObjectsByType<JourneyWardrobeRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(candidate => candidate.gameObject.scene == scene);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "/Modular girl_Rig.fbx");
        if (!room || !room.preview || !room.gameplayModelPrefab || !room.wardrobePanel || !source)
            throw new InvalidOperationException("Open First Grade of Elementary School and check the wardrobe and girl FBX.");
        var boy = room.gameplayModelPrefab.GetComponent<Animator>();
        if (!boy || !boy.avatar || !boy.avatar.isHuman || !boy.avatar.isValid)
            throw new InvalidOperationException("The wardrobe boy needs a valid Humanoid avatar.");
        if (!AssetDatabase.IsValidFolder(Output)) AssetDatabase.CreateFolder("Assets/Game/Characters", "JourneyGirl");

        var prefab = BuildGirl(source, boy.avatar);
        if (!room.TryGetComponent<JourneyGirlWardrobe>(out var selector))
            selector = Undo.AddComponent<JourneyGirlWardrobe>(room.gameObject);
        if (!selector) throw new InvalidOperationException("Could not add the wardrobe selector.");
        Undo.RecordObject(selector, "Connect wardrobe character switch");
        selector.girlPrefab = prefab;
        var panel = room.wardrobePanel.transform;
        var existing = panel.Find("Switch Character");
        if (!existing)
        {
            var font = panel.Find("Clothes Tab").GetComponentInChildren<TMP_Text>(true).font;
            var button = JourneyProgressSetup.MakeButton("Switch Character", panel, Vector2.zero,
                new Vector2(220, 64), "انتخاب دختر", font);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(0.79f, 0.875f);
            rect.anchorMax = new Vector2(0.98f, 0.975f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.rectTransform.anchorMin = new Vector2(0.04f, 0.06f);
            label.rectTransform.anchorMax = new Vector2(0.96f, 0.94f);
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14;
            label.fontSizeMax = 32;
            existing = rect;
        }
        selector.switchButton = existing.GetComponent<Button>();
        selector.switchLabel = existing.GetComponentInChildren<TMP_Text>(true);
        EditorUtility.SetDirty(selector);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = existing.gameObject;
        Debug.Log("Girl wardrobe ready. Save the scene and test Switch Character in Play mode.", selector);
    }

    private static GameObject BuildGirl(GameObject source, Avatar boy)
    {
        var root = Object.Instantiate(source);
        try
        {
            root.name = "JourneyGirl";
            if (!root.TryGetComponent<Animator>(out var animator))
                animator = root.AddComponent<Animator>();
            if (!animator) throw new InvalidOperationException("Could not add Animator to JourneyGirl.");
            animator.enabled = true;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.avatar = BuildAvatar(root, boy);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("URP Lit shader is missing.");
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers.Length != 25)
                throw new InvalidOperationException("Expected 25 skinned meshes in Modular girl_Rig. Check the FBX import settings.");
            foreach (var renderer in renderers)
            {
                string part = renderer.name;
                if (part == "Hair1" || part == "Hair2" || part == "Hair3")
                {
                    Object.DestroyImmediate(renderer.gameObject);
                    continue;
                }
                string material = part.StartsWith("Body_") ? "Body" : part == "Tongue" ? "Teeth" : part;
                renderer.sharedMaterial = MaterialFor(material, shader);
                renderer.enabled = true;
                renderer.gameObject.SetActive(part == "Body_Head" || part == "Body_Hands" ||
                    part == "Body_Feet" || part == "Eye" || part == "Eyebrow" || part == "Teeth" ||
                    part == "Tongue" || part == "Scarf" || part == "Top1" || part == "Pants1" || part == "Shose_1");
            }
            animator.Rebind();
            foreach (var bone in new[] { HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                         HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                if (!animator.GetBoneTransform(bone))
                    throw new InvalidOperationException("Girl avatar missing required binding: " + bone);
            var appearance = root.AddComponent<JourneyWardrobeAppearance>();
            appearance.isGirl = true;
            appearance.alternateTops = new[] { Variant("Top1_Color2"), Variant("Top2_Color2"), Variant("Top3_Color2") };
            appearance.alternateMantos = new[] { Variant("Dress2"), Variant("Dress3"), Variant("Dress4") };
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            if (!prefab || !prefab.TryGetComponent<Animator>(out var savedAnimator) ||
                !savedAnimator.avatar || !savedAnimator.avatar.isValid || !savedAnimator.avatar.isHuman)
                throw new InvalidOperationException("JourneyGirl prefab requires a root Animator with a valid Humanoid avatar.");
            return prefab;
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static Avatar BuildAvatar(GameObject root, Avatar boy)
    {
        // Both kits share the human bone names. Keep the girl's own proportions.
        var bones = root.GetComponentsInChildren<Transform>(true);
        var description = boy.humanDescription;
        foreach (var mapping in description.human)
            if (!bones.Any(t => t.name == mapping.boneName))
                throw new InvalidOperationException("Missing girl bone: " + mapping.boneName);
        foreach (var suffix in new[] { ".l", ".r" })
        {
            var arm = bones.First(t => t.name == "arm_stretch" + suffix);
            var elbow = bones.First(t => t.name == "forearm_stretch" + suffix);
            var hand = bones.First(t => t.name == "hand" + suffix);
            Vector3 axis = hand.position.x > arm.position.x ? Vector3.right : Vector3.left;
            arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, axis) * arm.rotation;
            elbow.rotation = Quaternion.FromToRotation(hand.position - elbow.position, axis) * elbow.rotation;
        }
        description.skeleton = bones.Select(t => new SkeletonBone
        {
            name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
        }).ToArray();
        var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
        if (!avatar || !avatar.isValid || !avatar.isHuman)
            throw new InvalidOperationException("Unity rejected the girl Humanoid mapping. Check the Avatar import log.");
        avatar.name = "JourneyGirlAvatar";
        string path = Output + "/JourneyGirlAvatar.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Avatar>(path);
        if (!existing) { AssetDatabase.CreateAsset(avatar, path); return avatar; }
        EditorUtility.CopySerialized(avatar, existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(avatar);
        return existing;
    }

    private static Texture2D Variant(string name)
    {
        string path = Kit + "/Texture2/Girl All _" + name + "_BaseColor.png";
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!texture) throw new InvalidOperationException("Missing wardrobe texture: " + path);
        return texture;
    }

    private static Material MaterialFor(string part, Shader shader)
    {
        string path = Output + "/" + part + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material;
        string prefix = Kit + "/Texture/Girl All _" + part + "_";
        string suffix = part == "Teeth" ? " (2).png" : ".png";
        var color = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "BaseColor" + suffix);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Normal" + suffix);
        if (!color || !normal) throw new InvalidOperationException("Missing girl textures for " + part);
        var gloss = Smoothness(prefix + "Roughness" + suffix, part);
        material = new Material(shader);
        material.SetTexture("_BaseMap", color);
        material.SetTexture("_BumpMap", normal);
        material.EnableKeyword("_NORMALMAP");
        material.SetTexture("_MetallicGlossMap", gloss);
        material.SetFloat("_Smoothness", 1f);
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Smoothness(string source, string part)
    {
        // URP Lit expects smoothness in alpha and metallic in red.
        string path = Output + "/" + part + "_MetallicSmoothness.png";
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(source))) throw new IOException(source);
            var pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(0, 0, 0, (byte)(255 - pixels[i].r));
            texture.Reinitialize(texture.width, texture.height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }
        finally { Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
