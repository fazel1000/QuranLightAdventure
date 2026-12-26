using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameCreator.Runtime.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Build-only normal-map exception. Discover the real player outfits (including
// inactive wardrobe choices) and the actual sword/armor inventory attachments.
// No global normal-map whitelist, NPC material prefix, or permanent edits.
internal static class JourneyPlayerNormalBuildPolicy
{
    internal const int MaximumNormalSize = 1024;
    private static readonly HashSet<string> MaterialPaths = new HashSet<string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, HashSet<string>> ModelMaterials =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    private static readonly HashSet<string> NormalPaths = new HashSet<string>(StringComparer.Ordinal);
    private static readonly HashSet<string> MaterialNotes = new HashSet<string>(StringComparer.Ordinal);
    private static readonly HashSet<string> NoNormalNotes = new HashSet<string>(StringComparer.Ordinal);
    private static HashSet<string> dependencies;
    private const string BoyFolder = "Assets/Hodaart/ModularBoysCharacters/Materials/Modulay Boy/";
    private const string GirlFolder = "Assets/Game/Characters/JourneyGirl/";

    // Actual modular character part names are Top1, Pants1, Hair1, Shose_1,
    // Scarf, Dress, etc. Body, skin, eyes, teeth, glasses and backpacks are
    // deliberately absent. Restrict the name test to playable character roots.
    private static readonly string[] PartPrefixes = {
        "top", "shirt", "tshirt", "pants", "trouser", "hair", "dress", "skirt",
        "scarf", "hijab", "manto", "robe", "coat", "shoe", "shose", "boot",
        "underwear", "belt", "hat", "hood", "headwear", "jacket", "sleeve",
        "armor", "armour", "helmet", "breastplate", "chestplate", "gauntlet",
        "greave", "pauldron", "shoulderpad", "sword"
    };

    private static string Normalize(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    private static bool IsClothingPart(string name)
    {
        string normalized = Normalize(name);
        if (normalized.StartsWith("mat", StringComparison.Ordinal)) normalized = normalized.Substring(3);
        return PartPrefixes.Any(prefix => normalized.StartsWith(prefix, StringComparison.Ordinal));
    }

    internal static bool IsSelectedNormalTexture(string path) => NormalPaths.Contains(path);
    internal static IEnumerable<string> SelectedNormalTextures => NormalPaths.OrderBy(x => x);

    internal static bool IsNormalSlot(Shader shader, string slot)
    {
        if (!shader || shader.FindPropertyIndex(slot) < 0) return false;
        string name = Normalize(slot);
        string display = Normalize(shader.GetPropertyDescription(shader.FindPropertyIndex(slot)));
        // Preserve only actual assigned normal/bump maps, not metallic,
        // masks, displacement, noise, or unrelated effect textures.
        return IsNormalName(name) || IsNormalName(display);
    }
    private static bool IsNormalName(string name) =>
        name == "bump" || name == "bumpmap" || name == "bumptex" ||
        name == "normal" || name == "normalmap" || name == "normaltex" ||
        name == "normaltexture" || name == "normalmaptexture" ||
        name == "tangentnormal" || name == "tangentspacenormal" ||
        name == "normalmaptangentspace";

    internal static void Collect(string[] paths, IList<string> report)
    {
        MaterialPaths.Clear(); ModelMaterials.Clear(); NormalPaths.Clear();
        MaterialNotes.Clear(); NoNormalNotes.Clear();
        dependencies = new HashSet<string>(paths, StringComparer.Ordinal);
        // The two saved model prefabs are exact game-owned assets, never
        // vendor demo characters. Only build dependencies can be selected.
        ReadModelPrefab("Assets/Game/Characters/JourneyModularBoy.prefab");
        ReadModelPrefab("Assets/Game/Characters/JourneyGirl/JourneyGirl.prefab");

        // These two precise material folders supplement scene/prefab discovery
        // for wardrobe variants referenced indirectly. No other character pack
        // (including the Old Man and separate Boy NPC materials) is selected.
        foreach (string path in paths)
            if (path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                (path.StartsWith(BoyFolder, StringComparison.Ordinal) || path.StartsWith(GirlFolder, StringComparison.Ordinal)) &&
                IsClothingPart(Path.GetFileNameWithoutExtension(path)))
                Register(AssetDatabase.LoadAssetAtPath<Material>(path));

        int swordItems = 0, armorItems = 0;
        foreach (string path in paths.Where(p => p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)))
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            try
            {
                if (opened) scene = EditorSceneManager.OpenPreviewScene(path);
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("Cannot inspect build scene for player equipment: " + path);
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var room in root.GetComponentsInChildren<JourneyWardrobeRoom>(true))
                    {
                        if (!room.player || !room.player.IsPlayer) continue;
                        ReadCharacter(room.gameplayModelPrefab);
                        if (room.preview) ReadCharacter(room.preview.gameObject);
                        var girl = room.GetComponent<JourneyGirlWardrobe>();
                        if (girl) ReadCharacter(girl.girlPrefab);
                        var characters = room.GetComponent<JourneyWardrobeCharacters>();
                        if (characters) ReadCharacter(characters.cartoonGameplayPrefab);
                    }
                    foreach (var character in root.GetComponentsInChildren<Character>(true))
                        if (character.IsPlayer) ReadCharacter(character.gameObject);
                    foreach (var inventory in root.GetComponentsInChildren<JourneyEquipmentInventory>(true))
                    {
                        var player = inventory.player ? inventory.player : inventory.GetComponent<Character>();
                        if (!player || !player.IsPlayer || inventory.items == null) continue;
                        foreach (var item in inventory.items)
                        {
                            if (item == null) continue;
                            if (item.category == JourneyEquipmentInventory.Category.Sword) swordItems++;
                            else if (item.category == JourneyEquipmentInventory.Category.Armor) armorItems++;
                            else continue; // shield/scuba are not part of this exception
                            if (item.previewModel) ReadEquipment(item.previewModel);
                            if (item.attachments != null)
                                foreach (var attachment in item.attachments)
                                    if (attachment != null && attachment.root) ReadEquipment(attachment.root.gameObject);
                        }
                    }
                }
            }
            finally
            {
                // Read-only preview: never save, dirty or replace an open scene.
                if (opened && scene.IsValid() && EditorSceneManager.IsPreviewScene(scene))
                    EditorSceneManager.ClosePreviewScene(scene);
            }
        }
        report.Add("Player normal policy: only outfits/hair and Sword/Armor equipment; target max 1024.");
        report.Add("Inventory sword items: " + swordItems + "; armor items: " + armorItems +
            "; distinct selected normal texture paths: " + NormalPaths.Count);
        foreach (string line in MaterialNotes.OrderBy(x => x)) report.Add("PLAYER NORMAL: " + line);
        foreach (string line in NoNormalNotes.OrderBy(x => x)) report.Add("PLAYER MATERIAL WITHOUT ASSIGNED NORMAL: " + line);
    }

    private static void ReadModelPrefab(string path)
    {
        if (dependencies.Contains(path)) ReadCharacter(AssetDatabase.LoadAssetAtPath<GameObject>(path));
    }
    private static void ReadCharacter(GameObject root)
    {
        if (!root) return;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            bool part = IsClothingPart(renderer.name);
            foreach (var material in renderer.sharedMaterials)
                if (material && (part || IsClothingPart(material.name))) Register(material);
        }
        foreach (var appearance in root.GetComponentsInChildren<JourneyWardrobeAppearance>(true))
            if (appearance.hatOptions != null)
                foreach (var hat in appearance.hatOptions) if (hat) ReadEquipment(hat);
    }
    private static void ReadEquipment(GameObject root)
    {
        if (!root) return;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            foreach (var material in renderer.sharedMaterials) Register(material);
        }
    }
    private static void Register(Material material)
    {
        if (!material || !material.shader) return;
        string path = AssetDatabase.GetAssetPath(material);
        if (string.IsNullOrEmpty(path) || !dependencies.Contains(path)) return;
        if (path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            MaterialPaths.Add(path);
        else if (AssetImporter.GetAtPath(path) is ModelImporter)
        {
            if (!ModelMaterials.TryGetValue(path, out var names))
                ModelMaterials[path] = names = new HashSet<string>(StringComparer.Ordinal);
            names.Add(material.name);
        }
        else return;
        bool found = false;
        foreach (string slot in material.GetTexturePropertyNames())
            if (IsNormalSlot(material.shader, slot) && material.GetTexture(slot) is Texture texture && texture)
            {
                found = true;
                string texPath = AssetDatabase.GetAssetPath(texture);
                if (!string.IsNullOrEmpty(texPath)) NormalPaths.Add(texPath);
                MaterialNotes.Add(path + " / " + material.name + " / " + slot + " -> " + texPath);
            }
        if (!found) NoNormalNotes.Add(path + " / " + material.name);
    }

    internal static bool KeepNormal(Material material, string path, string slot, Texture texture)
    {
        if (!material || !texture || !IsNormalSlot(material.shader, slot)) return false;
        if (MaterialPaths.Contains(path)) return true;
        if (ModelMaterials.TryGetValue(path, out var names) && names.Contains(material.name)) return true;
        // An import worker has its own static state. The exact per-model
        // material names are staged on disk, not a broad whitelist.
        if (JourneyTextureBuildOptimization.IsModelStaged(path))
        {
            string marker = Path.Combine(JourneyTextureBuildOptimization.ModelMarkers, path + ".normals");
            if (File.Exists(marker) && File.ReadLines(marker).Contains(material.name, StringComparer.Ordinal)) return true;
        }
        return false;
    }
    internal static void StageModelNames(string path)
    {
        if (!ModelMaterials.TryGetValue(path, out var names) || names.Count == 0) return;
        string marker = Path.Combine(JourneyTextureBuildOptimization.ModelMarkers, path + ".normals");
        Directory.CreateDirectory(Path.GetDirectoryName(marker));
        File.WriteAllLines(marker, names.OrderBy(x => x));
    }
    internal static void RememberNormal(Texture texture)
    {
        if (!texture) return;
        string path = AssetDatabase.GetAssetPath(texture);
        if (!string.IsNullOrEmpty(path)) NormalPaths.Add(path);
    }
}
