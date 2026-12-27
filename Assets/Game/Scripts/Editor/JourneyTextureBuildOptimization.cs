using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal sealed class JourneyTextureBuildOptimization : BuildPlayerProcessor, IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    internal const int MaximumTextureSize = 1024;
    private const int MainTerrainTextureSize = 2048;
    private static readonly HashSet<string> GroundTextures = new HashSet<string>(StringComparer.Ordinal);
    private const string TerrainGuid = "aa400634e1f2a3640903e697800a12d7";
    private const string Backups = "Library/JourneyTextureBuildBackup";
    internal const string ModelMarkers = "Library/JourneyTextureBuildModelImports";
    internal static string ModelMode => Path.Combine(ModelMarkers, "active.flag");
    private const string ReportPath = "Library/JourneyTextureBuildReport.txt";
    private const string ResourceMoves = "Library/JourneyTextureBuildResourceMoves";
    private const string StagedFolder = "Assets/Editor/JourneyBuildTextureStaging";
    private const ImportAssetOptions ReimportOptions = ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;
    public override int callbackOrder => 9000;
    private static bool preparing;
    private static string[] requestedScenes;
    private static readonly HashSet<string> RemovedMaps = new HashSet<string>(StringComparer.Ordinal);
    private static readonly HashSet<string> RemainingDependencies = new HashSet<string>(StringComparer.Ordinal);
    private static readonly List<string> Notes = new List<string>();
    private static readonly Dictionary<string, int> ConfiguredLimits = new Dictionary<string, int>(StringComparer.Ordinal);
    private static readonly Dictionary<string, int> BuildLimits = new Dictionary<string, int>(StringComparer.Ordinal);

    static JourneyTextureBuildOptimization()
    {
        if (!AssetDatabase.IsAssetImportWorkerProcess() &&
            (Directory.Exists(Backups) || Directory.Exists(ModelMarkers) || Directory.Exists(ResourceMoves))) WatchForInterruptedBuild();
    }

    // Capture the actual Build Profiles / scripted build scene list. The
    // normal preprocess callback still does the reversible asset staging.
    public override void PrepareForBuild(BuildPlayerContext context)
    {
        requestedScenes = context.BuildPlayerOptions.scenes;
    }

    private static void WatchForInterruptedBuild()
    {
        EditorApplication.update -= RecoverWhenIdle;
        EditorApplication.update += RecoverWhenIdle;
    }

    private static void RecoverWhenIdle()
    {
        if (!preparing && !BuildPipeline.isBuildingPlayer && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            Restore();
            EditorApplication.update -= RecoverWhenIdle;
        }
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        preparing = true;
        try
        {
            Restore();
            WatchForInterruptedBuild();
            RemovedMaps.Clear();
            RemainingDependencies.Clear();
            Notes.Clear();
            BuildLimits.Clear();
            ReadConfiguredLimits(true);
            if (GroundTextures.Count > 0 && !TextureMipmapLimitGroups.HasGroup(JourneyGraphicsSettings.GroundGroup))
                TextureMipmapLimitGroups.CreateGroup(JourneyGraphicsSettings.GroundGroup);
            string[] initial = BuildDependencies(requestedScenes);
            JourneyPlayerNormalBuildPolicy.Collect(initial, Notes);
            string platform = PlatformName(report.summary.platform);
            Notes.Add("Target: " + report.summary.platform + "; general max imported texture dimension: " + MaximumTextureSize +
                "; main Terrain diffuse max: " + MainTerrainTextureSize);
            Notes.Add("Initial dependency paths: " + initial.Length);
            int materials = 0, layers = 0, models = 0, capped = 0, imported = 0;
            int processed = 0;

            // Clear actual serialized material references before Unity collects
            // the final dependencies. Unused surface maps can then disappear
            // from the player instead of just being disabled via keywords.
            foreach (string path in initial)
            {
                if (!EditableAsset(path)) continue;
                if (path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                {
                    if (StripMaterial(path)) materials++;
                }
                else if (path.EndsWith(".terrainlayer", StringComparison.OrdinalIgnoreCase))
                {
                    if (StripLayer(path)) layers++;
                }
                else if (AssetImporter.GetAtPath(path) is ModelImporter)
                {
                    if (StripEmbeddedModelMaterials(path)) models++;
                }
                else continue;
                ReleaseAfterBatch(++processed);
            }

            // Recompute after stripping so removed maps that have no other
            // references are not unnecessarily reimported. New assets and
            // Resources/preloaded dependencies are discovered every build.
            ExcludeUnusedSurfaceResources(initial, requestedScenes);
            string[] remaining = BuildDependencies(requestedScenes);
            foreach (string path in remaining) RemainingDependencies.Add(path);
            foreach (string path in remaining)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                imported++;
                int limit = ResolveLimit(path, importer, platform, out string reason);
                BuildLimits[path] = limit;
                if (!EditableAsset(path))
                {
                    if (EffectiveLimit(importer, platform) > limit)
                        Notes.Add("Read-only package texture; inspect if packed: " + path);
                    continue;
                }
                if (JourneyPlayerNormalBuildPolicy.IsSelectedNormalTexture(path))
                {
                    // Only selected player normal maps: set the actual build
                    // platform maximum to 1024, overriding any larger exception.
                    // The source is not artificially upscaled if smaller.
                    ApplyConfiguredLimit(path, importer, platform, JourneyPlayerNormalBuildPolicy.MaximumNormalSize);
                    Notes.Add("PLAYER NORMAL TARGET 1024: " + path);
                }
                else if (ConfiguredLimits.ContainsKey(path))
                {
                    // Preserve the original Main Terrain behavior: exactly
                    // 2048 on the build target, with default settings intact.
                    ApplyConfiguredLimit(path, importer, platform, limit);
                    Notes.Add("EXCEPTION " + limit + ": " + path + " (" + reason + ")");
                }
                else if (limit > MaximumTextureSize)
                    Notes.Add("EXCEPTION " + limit + ": " + path + " (" + reason + ")");
                else if (CapTexture(path, importer, platform)) capped++;
                ReleaseAfterBatch(++processed);
            }

            Notes.Add("Materials changed: " + materials + "; terrain layers changed: " + layers + "; model imports changed: " + models);
            Notes.Add("Remaining imported textures: " + imported + "; import settings capped: " + capped);
            Notes.Add("Distinct removed texture references: " + RemovedMaps.Count);
            foreach (string map in RemovedMaps.OrderBy(x => x))
                Notes.Add((RemainingDependencies.Contains(map) ? "Still referenced elsewhere (base/UI/Resources/etc.): " : "No remaining dependency: ") + map);
            WriteReport();
            Debug.Log("Journey texture build: general max " + MaximumTextureSize + ", Terrain exception " + MainTerrainTextureSize + ", capped " + capped +
                " texture importers; stripped surface maps in " + materials + " materials, " + layers +
                " TerrainLayers and " + models + " models. See " + ReportPath);
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        catch
        {
            Restore();
            throw;
        }
        finally
        {
            requestedScenes = null;
            preparing = false;
        }
    }

    private static bool EditableAsset(string path) => path.StartsWith("Assets/", StringComparison.Ordinal)
        && !path.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase);

    private static string[] BuildDependencies(string[] scenes, HashSet<string> excludedResourceRoots = null)
    {
        var roots = new HashSet<string>(StringComparer.Ordinal);
        if (scenes != null)
        {
            foreach (string scene in scenes)
                if (!string.IsNullOrEmpty(scene)) roots.Add(scene);
            if (roots.Count == 0)
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (scene.isLoaded && !string.IsNullOrEmpty(scene.path)) roots.Add(scene.path);
                }
        }
        if (roots.Count == 0)
            foreach (var scene in EditorBuildSettings.scenes)
                if (scene.enabled) roots.Add(scene.path);
        foreach (var asset in PlayerSettings.GetPreloadedAssets())
            if (asset)
            {
                string path = AssetDatabase.GetAssetPath(asset);
                if (!string.IsNullOrEmpty(path)) roots.Add(path);
            }
        var pipeline = GraphicsSettings.defaultRenderPipeline;
        if (pipeline) roots.Add(AssetDatabase.GetAssetPath(pipeline));
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            var qualityPipeline = QualitySettings.GetRenderPipelineAssetAt(i);
            if (qualityPipeline) roots.Add(AssetDatabase.GetAssetPath(qualityPipeline));
        }
        roots.Remove("");
        foreach (string path in AssetDatabase.GetAllAssetPaths())
            if ((path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
                path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0 &&
                path.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) < 0 &&
                !path.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase) &&
                !AssetDatabase.IsValidFolder(path) &&
                (excludedResourceRoots == null || !excludedResourceRoots.Contains(path))) roots.Add(path);
        return AssetDatabase.GetDependencies(roots.ToArray(), true).Distinct().OrderBy(x => x).ToArray();
    }

    // Resources includes every file even if its Material reference was
    // removed. Exclude only identified PBR/effect maps with no remaining
    // serialized reference, preserving their GUIDs and original bytes.
    // Unknown or shared Resources textures are intentionally retained.
    private static void ExcludeUnusedSurfaceResources(string[] initial, string[] scenes)
    {
        var candidates = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in initial)
        {
            if (!EditableAsset(path) || path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) < 0 ||
                !(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool explicitSurface = importer.textureType == TextureImporterType.NormalMap ||
                SurfaceNames.Any(part => name.Contains(part)) ||
                name.EndsWith("_mask") || name.EndsWith("_ao") || name.EndsWith("_orm") || name.EndsWith("_rma");
            // Verified vendor pack: these are standalone effect resources,
            // not game UI or audio-related textures.
            bool crystalEffect = path.StartsWith("Assets/SineVFX/TranslucentCrystals/Resources/", StringComparison.Ordinal) &&
                (path.Contains("/Textures/CrystalMaps/") || path.Contains("/Textures/Ramps/") ||
                 name == "prototypegrid_emission");
            if ((RemovedMaps.Contains(path) && explicitSurface) || crystalEffect) candidates.Add(path);
        }
        if (candidates.Count == 0) return;
        var stillReferenced = new HashSet<string>(BuildDependencies(scenes, candidates), StringComparer.Ordinal);
        foreach (string path in candidates.OrderBy(x => x))
        {
            if (stillReferenced.Contains(path))
            {
                Notes.Add("Surface Resource retained (another asset references it): " + path);
                continue;
            }
            StageResource(path);
            Notes.Add("Excluded unreferenced surface Resource: " + path);
        }
    }

    private static void StageResource(string path)
    {
        if (!Directory.Exists(ResourceMoves))
        {
            if (AssetDatabase.IsValidFolder(StagedFolder))
                throw new BuildFailedException("Reserved Journey texture staging folder already exists: " + StagedFolder);
            Directory.CreateDirectory(ResourceMoves);
            File.WriteAllText(Path.Combine(ResourceMoves, "owned.flag"), "Journey");
            if (!AssetDatabase.IsValidFolder("Assets/Editor")) AssetDatabase.CreateFolder("Assets", "Editor");
            string folder = AssetDatabase.CreateFolder("Assets/Editor", "JourneyBuildTextureStaging");
            if (string.IsNullOrEmpty(folder)) throw new BuildFailedException("Cannot create temporary texture staging folder.");
        }
        string guid = AssetDatabase.AssetPathToGUID(path);
        if (string.IsNullOrEmpty(guid)) throw new BuildFailedException("Cannot identify texture: " + path);
        string destination = StagedFolder + "/" + guid + Path.GetExtension(path);
        string marker = Path.Combine(ResourceMoves, guid + ".move");
        File.WriteAllLines(marker + ".pending", new[] { path, destination });
        File.Move(marker + ".pending", marker);
        string error = AssetDatabase.MoveAsset(path, destination);
        if (!string.IsNullOrEmpty(error)) throw new BuildFailedException("Cannot stage texture " + path + ": " + error);
        RemovedMaps.Add(path);
    }

    private static void RestoreResources()
    {
        if (!Directory.Exists(ResourceMoves)) return;
        foreach (string marker in Directory.GetFiles(ResourceMoves, "*.move"))
        {
            string[] move = File.ReadAllLines(marker);
            if (move.Length != 2) throw new IOException("Invalid Journey texture restore record: " + marker);
            bool originalExists = File.Exists(move[0]), stagedExists = File.Exists(move[1]);
            if (originalExists && stagedExists)
                throw new IOException("Cannot restore texture without overwriting original: " + move[0]);
            if (!originalExists && !stagedExists)
                throw new IOException("Texture restoration needs attention: " + move[0]);
            if (stagedExists)
            {
                string error = AssetDatabase.MoveAsset(move[1], move[0]);
                if (!string.IsNullOrEmpty(error)) throw new IOException("Cannot restore texture " + move[0] + ": " + error);
            }
            File.Delete(marker);
        }
        if (File.Exists(Path.Combine(ResourceMoves, "owned.flag")) && AssetDatabase.IsValidFolder(StagedFolder))
        {
            // Never delete a nonempty or user-populated folder.
            if (Directory.GetFileSystemEntries(StagedFolder).Length == 0) AssetDatabase.DeleteAsset(StagedFolder);
        }
        Directory.Delete(ResourceMoves, true);
    }

    private static string PlatformName(BuildTarget target)
    {
        string platform = BuildPipeline.GetBuildTargetGroup(target).ToString();
        if (platform == "iOS") return "iPhone";
        if (platform == "WSA") return "Windows Store Apps";
        return platform;
    }

    private static void ReadConfiguredLimits(bool logMissingTerrain)
    {
        ConfiguredLimits.Clear();
        GroundTextures.Clear();
        // Keep the original configurable Terrain GUID and fallback intact.
        string terrainPath = AssetDatabase.GUIDToAssetPath(JourneyTerrainBuildSettings.instance.ResolveGuid(TerrainGuid));
        var terrainData = string.IsNullOrEmpty(terrainPath) ? null : AssetDatabase.LoadAssetAtPath<TerrainData>(terrainPath);
        if (terrainData)
        {
            foreach (TerrainLayer layer in terrainData.terrainLayers)
            {
                if (!layer || !layer.diffuseTexture) continue;
                string path = AssetDatabase.GetAssetPath(layer.diffuseTexture);
                if (EditableAsset(path))
                {
                    GroundTextures.Add(path);
                    ConfiguredLimits[path] = MainTerrainTextureSize;
                }
            }
        }
        else if (logMissingTerrain)
        {
            Debug.LogWarning("Journey: configured Main TerrainData is missing. Assign it in Project Settings > Journey > Graphics.");
            Notes.Add("WARNING: Main TerrainData not found; 2048 terrain exception could not be resolved.");
        }
        // A selected individual texture can override the general or terrain limit.
        JourneyTerrainBuildSettings.instance.AddTextureSizeExceptions(ConfiguredLimits);
        foreach (var ground in GroundTextures) ConfiguredLimits[ground] = MainTerrainTextureSize;
    }

    private static int ResolveLimit(string path, TextureImporter importer, string platform, out string reason)
    {
        if (JourneyPlayerNormalBuildPolicy.IsSelectedNormalTexture(path))
        {
            reason = "player clothing/hair/sword/armor Normal Map";
            return JourneyPlayerNormalBuildPolicy.MaximumNormalSize;
        }
        if (ConfiguredLimits.TryGetValue(path, out int configured))
        {
            reason = "Main Terrain or explicit Project Settings exception";
            return configured;
        }
        var target = importer.GetPlatformTextureSettings(platform);
        if (JourneyTerrainBuildSettings.instance.PreserveHigherPlatformOverrides &&
            target.overridden && target.maxTextureSize > MaximumTextureSize &&
            target.maxTextureSize != importer.maxTextureSize)
        {
            reason = "pre-existing custom platform resolution";
            return target.maxTextureSize;
        }
        reason = "general texture policy";
        return MaximumTextureSize;
    }

    private static int AuditLimit(string path, TextureImporter importer, string platform)
    {
        if (JourneyPlayerNormalBuildPolicy.IsSelectedNormalTexture(path))
            return JourneyPlayerNormalBuildPolicy.MaximumNormalSize;
        if (BuildLimits.TryGetValue(path, out int limit)) return limit;
        if (ConfiguredLimits.TryGetValue(path, out limit)) return limit;
        return importer != null ? ResolveLimit(path, importer, platform, out _) : MaximumTextureSize;
    }

    private static void ApplyConfiguredLimit(string path, TextureImporter importer, string platform, int limit)
    {
        var settings = importer.GetPlatformTextureSettings(platform);
        bool ground = GroundTextures.Contains(path) && limit == MainTerrainTextureSize;
        if (ground)
        {
            importer.GetSourceTextureWidthAndHeight(out int w, out int h);
            ground = Mathf.Max(w, h) > MaximumTextureSize;
        }
        if (!ground && settings.overridden && settings.maxTextureSize == limit) return;
        Backup(path + ".meta");
        if (ground)
        {
            importer.mipmapEnabled = true;
            importer.ignoreMipmapLimit = false;
            importer.mipmapLimitGroupName = JourneyGraphicsSettings.GroundGroup;
            Notes.Add("Main terrain diffuse group 2048 / 1024: " + path);
        }
        if (!settings.overridden)
        {
            settings = importer.GetDefaultPlatformTextureSettings();
            settings.name = platform;
            settings.overridden = true;
        }
        settings.maxTextureSize = limit;
        importer.SetPlatformTextureSettings(settings);
        importer.SaveAndReimport();
        var refreshed = AssetImporter.GetAtPath(path) as TextureImporter;
        if (refreshed == null || EffectiveLimit(refreshed, platform) != limit ||
            (ground && (!refreshed.mipmapEnabled || refreshed.ignoreMipmapLimit ||
                refreshed.mipmapLimitGroupName != JourneyGraphicsSettings.GroundGroup)))
            throw new BuildFailedException("Another import rule prevented the configured Journey texture exception: " + path);
    }

    private static int EffectiveLimit(TextureImporter importer, string platform)
    {
        var settings = importer.GetPlatformTextureSettings(platform);
        return settings.overridden ? settings.maxTextureSize : importer.maxTextureSize;
    }

    private static bool CapTexture(string path, TextureImporter importer, string platform)
    {
        var defaults = importer.GetDefaultPlatformTextureSettings();
        var target = importer.GetPlatformTextureSettings(platform);
        bool capDefault = defaults.maxTextureSize > MaximumTextureSize;
        bool capTarget = target.overridden && target.maxTextureSize > MaximumTextureSize;
        if (!capDefault && !capTarget) return false;

        // Never upscale existing 256/512 imports. Preserve compression,
        // sprite slicing, color space and every other importer option.
        int oldLimit = EffectiveLimit(importer, platform);
        Backup(path + ".meta");
        if (capDefault)
        {
            importer.maxTextureSize = MaximumTextureSize;
        }
        if (capTarget)
        {
            target.maxTextureSize = MaximumTextureSize;
            importer.SetPlatformTextureSettings(target);
        }
        importer.SaveAndReimport();
        var refreshed = AssetImporter.GetAtPath(path) as TextureImporter;
        if (refreshed == null || refreshed.maxTextureSize > MaximumTextureSize ||
            EffectiveLimit(refreshed, platform) > MaximumTextureSize)
            throw new BuildFailedException("Another import rule prevented Journey's 1024 cap: " + path);
        Notes.Add("Cap " + oldLimit + " -> " + EffectiveLimit(refreshed, platform) + ": " + path);
        return true;
    }

    private static void Remember(Texture texture)
    {
        string path = AssetDatabase.GetAssetPath(texture);
        if (!string.IsNullOrEmpty(path)) RemovedMaps.Add(path);
    }

    private static bool StripLayer(string path)
    {
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (!layer || (!layer.normalMapTexture && !layer.maskMapTexture)) return false;
        SaveAndBackup(layer, path);
        if (layer.normalMapTexture) Remember(layer.normalMapTexture);
        if (layer.maskMapTexture) Remember(layer.maskMapTexture);
        layer.normalMapTexture = null;
        layer.maskMapTexture = null;
        Save(layer);
        return true;
    }

    private static bool StripMaterial(string path)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material || !material.shader) return false;
        var serialized = new SerializedObject(material);
        var slots = serialized.FindProperty("m_SavedProperties.m_TexEnvs");
        if (slots == null) return false;
        bool changed = false, preserveNormal = false;
        for (int i = 0; i < slots.arraySize; i++)
        {
            var entry = slots.GetArrayElementAtIndex(i);
            string slot = entry.FindPropertyRelative("first").stringValue;
            var texture = entry.FindPropertyRelative("second.m_Texture");
            if (!(texture.objectReferenceValue is Texture value) || IsBaseTexture(material.shader, slot)) continue;
            if (JourneyPlayerNormalBuildPolicy.KeepNormal(material, path, slot, value))
            {
                preserveNormal = true;
                JourneyPlayerNormalBuildPolicy.RememberNormal(value);
                continue;
            }
            if (!changed) SaveAndBackup(material, path);
            Remember(value);
            texture.objectReferenceValue = null;
            changed = true;
        }
        bool enableNormal = preserveNormal && UsesStandardNormalKeyword(material) && !material.IsKeywordEnabled("_NORMALMAP");
        if (!changed && !enableNormal) return false;
        if (!changed) SaveAndBackup(material, path);
        else serialized.ApplyModifiedPropertiesWithoutUndo();
        DisableSurfaceKeywords(material, preserveNormal);
        if (enableNormal) material.EnableKeyword("_NORMALMAP");
        Save(material);
        return true;
    }

    private static bool UsesStandardNormalKeyword(Material material)
    {
        string shaderName = material.shader.name;
        return material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap") &&
            (shaderName == "Universal Render Pipeline/Lit" || shaderName == "Universal Render Pipeline/Simple Lit" ||
             shaderName == "Standard" || shaderName == "Standard (Specular setup)");
    }

    // Embedded FBX materials are generated by ModelImporter and cannot be
    // saved as ordinary .mat files. Reimport only models that actually have
    // extra maps, using a build-scoped importer callback. A disk marker also
    // works in Unity's asset import worker processes and after interruption.
    private static bool StripEmbeddedModelMaterials(string path)
    {
        bool needsStrip = false;
        foreach (var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
        {
            if (!material || !material.shader) continue;
            foreach (string slot in material.GetTexturePropertyNames())
                if (material.GetTexture(slot) is Texture texture && !IsBaseTexture(material.shader, slot))
                {
                    if (JourneyPlayerNormalBuildPolicy.KeepNormal(material, path, slot, texture))
                    {
                        JourneyPlayerNormalBuildPolicy.RememberNormal(texture);
                        continue;
                    }
                    Remember(texture);
                    needsStrip = true;
                }
        }
        if (!needsStrip) return false;
        Directory.CreateDirectory(ModelMarkers);
        File.WriteAllText(ModelMode, "active");
        string marker = Path.Combine(ModelMarkers, path + ".flag");
        Directory.CreateDirectory(Path.GetDirectoryName(marker));
        File.WriteAllText(marker, path);
        JourneyPlayerNormalBuildPolicy.StageModelNames(path);
        AssetDatabase.ImportAsset(path, ReimportOptions);
        foreach (var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
            if (material && material.shader)
                foreach (string slot in material.GetTexturePropertyNames())
                    if (material.GetTexture(slot) is Texture texture && texture &&
                        !IsBaseTexture(material.shader, slot) &&
                        !JourneyPlayerNormalBuildPolicy.KeepNormal(material, path, slot, texture))
                        throw new BuildFailedException("Embedded model material still contains a non-base map: " + path + " / " + material.name + " / " + slot);
        return true;
    }

    internal static bool IsModelStaged(string path) => File.Exists(ModelMode) &&
        File.Exists(Path.Combine(ModelMarkers, path + ".flag"));

    internal static void StripImportedMaterial(Material material, string assetPath)
    {
        if (!material || !material.shader) return;
        bool changed = false, preserveNormal = false;
        foreach (string slot in material.GetTexturePropertyNames())
        {
            var texture = material.GetTexture(slot);
            if (!texture || IsBaseTexture(material.shader, slot)) continue;
            if (JourneyPlayerNormalBuildPolicy.KeepNormal(material, assetPath, slot, texture))
            {
                preserveNormal = true;
                continue;
            }
            material.SetTexture(slot, null);
            changed = true;
        }
        if (changed) DisableSurfaceKeywords(material, preserveNormal);
        if (preserveNormal && UsesStandardNormalKeyword(material)) material.EnableKeyword("_NORMALMAP");
    }

    private static readonly string[] SurfaceKeywords = {
        "_NORMALMAP", "_PARALLAXMAP", "_OCCLUSIONMAP", "_METALLICSPECGLOSSMAP",
        "_METALLICGLOSSMAP", "_SPECGLOSSMAP", "_DETAIL_MULX2", "_DETAIL_SCALED",
        "_CLEARCOATMAP", "_NORMALMAP_TANGENT_SPACE", "_MASKMAP", "_DETAIL_MAP"
    };

    private static void DisableSurfaceKeywords(Material material, bool preserveNormal = false)
    {
        foreach (string keyword in SurfaceKeywords)
        {
            if (preserveNormal && (keyword == "_NORMALMAP" || keyword == "_NORMALMAP_TANGENT_SPACE")) continue;
            material.DisableKeyword(keyword);
        }
    }

    private static readonly string[] SurfaceNames = {
        "normal", "bump", "rough", "smooth", "metal", "occlusion", "ambientoccl",
        "specular", "specgloss", "parallax", "height", "displacement", "emissi",
        "maskmap", "detail", "clearcoat", "gloss", "noise", "foam"
    };

    internal static bool IsBaseTexture(Shader shader, string slot)
    {
        int index = shader.FindPropertyIndex(slot);
        // Old saved slots no longer present on this shader are unused.
        if (index < 0) return false;
        string name = slot.Replace("_", "").ToLowerInvariant();
        string shaderName = shader.name.ToLowerInvariant();
        if ((shader.GetPropertyFlags(index) & ShaderPropertyFlags.MainTexture) != 0) return true;
        if (shaderName.StartsWith("skybox/") &&
            (name == "tex" || name == "cubemap" || name == "fronttex" ||
             name == "backtex" || name == "lefttex" || name == "righttex" || name == "uptex" || name == "downtex")) return true;
        // The extra alpha texture of ETC1 sprites is part of their base
        // image, not a PBR effect. Font/UI textures remain usable.
        if ((shaderName.StartsWith("ui/") || shaderName.StartsWith("sprites/") ||
             shaderName.Contains("textmeshpro")) && name == "alphatex") return true;
        foreach (string part in SurfaceNames) if (name.Contains(part)) return false;
        // Shader Graph can generate opaque reference names; the display
        // label still identifies a Base Color, Albedo, or Diffuse input.
        string display = (shader.GetPropertyDescription(index) ?? "").Replace(" ", "").Replace("_", "").ToLowerInvariant();
        bool displayIsSurface = SurfaceNames.Any(part => display.Contains(part));
        if (!displayIsSurface && (display.StartsWith("basecolor", StringComparison.Ordinal) ||
            display.StartsWith("albedo", StringComparison.Ordinal) || display.StartsWith("diffuse", StringComparison.Ordinal) ||
            display == "basemap" || display == "maintexture" || display == "maintex")) return true;
        // Blend weights are functional Terrain data, not a PBR appearance map.
        if (shaderName.Contains("terrain") && name.StartsWith("control", StringComparison.Ordinal)) return true;
        return name == "maintex" || name == "maintexture" || name == "basemap" ||
            name == "basecolor" || name == "basecolormap" || name == "basecolortexture" ||
            name == "albedo" || name == "albedomap" || name == "albedotex" || name == "albedotexture" ||
            name == "diffuse" || name == "diffusemap" || name == "diffusetex" || name == "diffusetexture" ||
            name == "colormap" || name == "colortex" || name == "colortexture" ||
            name == "texture" || name == "texture2d" ||
            name.StartsWith("basecolor", StringComparison.Ordinal) || name.StartsWith("albedo", StringComparison.Ordinal) ||
            name.StartsWith("diffuse", StringComparison.Ordinal) ||
            // Terrain shaders use multiple diffuse layers, all base colors.
            (shaderName.Contains("terrain") && name.StartsWith("splat", StringComparison.Ordinal));
    }

    [MenuItem("Quran Kids/Build/Check 1024 Texture Policy")]
    private static void AuditBeforeBuild()
    {
        if (BuildPipeline.isBuildingPlayer || preparing)
        { Debug.LogWarning("Wait until the current build has finished."); return; }
        string platform = PlatformName(EditorUserBuildSettings.activeBuildTarget);
        ReadConfiguredLimits(false);
        var deps = BuildDependencies(null);
        int textures = 0, above = 0, exceptions = 0;
        var lines = new List<string> { "Non-mutating pre-build texture audit: " + platform, "Dependencies: " + deps.Length };
        JourneyPlayerNormalBuildPolicy.Collect(deps, lines);
        foreach (string path in deps)
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                textures++;
                int limit = ResolveLimit(path, importer, platform, out string reason);
                if (JourneyPlayerNormalBuildPolicy.IsSelectedNormalTexture(path))
                {
                    exceptions++;
                    lines.Add("PLAYER NORMAL TARGET 1024: " + path + " (currently " + EffectiveLimit(importer, platform) + ")");
                    continue;
                }
                if (ConfiguredLimits.ContainsKey(path) || limit > MaximumTextureSize)
                {
                    exceptions++;
                    lines.Add("EXCEPTION " + limit + ": " + path + " (" + reason + ")");
                    continue;
                }
                if (importer.maxTextureSize > limit || EffectiveLimit(importer, platform) > limit)
                {
                    above++;
                    lines.Add((EditableAsset(path) ? "Will cap default/target " : "Read-only package default/target ") + importer.maxTextureSize + "/" +
                        EffectiveLimit(importer, platform) + ": " + path);
                }
            }
        lines.Insert(2, "Imported textures: " + textures + "; above policy: " + above + "; exceptions: " + exceptions);
        File.WriteAllLines(ReportPath, lines);
        Debug.Log("Journey check: " + above + " of " + textures + " imported dependencies need the 1024 policy; " + exceptions + " exceptions. " +
            "Nothing changed yet; normal Build applies it automatically. See " + ReportPath);
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        try
        {
            var packed = new HashSet<string>(StringComparer.Ordinal);
            var packedTextures = new HashSet<string>(StringComparer.Ordinal);
            int generated = 0;
            if (report.packedAssets != null)
                foreach (var archive in report.packedAssets)
                    foreach (var asset in archive.contents)
                    {
                        if (string.IsNullOrEmpty(asset.sourceAssetPath))
                        {
                            if (asset.type != null && typeof(Texture).IsAssignableFrom(asset.type)) generated++;
                            continue;
                        }
                        packed.Add(asset.sourceAssetPath);
                        if (asset.type != null && typeof(Texture).IsAssignableFrom(asset.type))
                            packedTextures.Add(asset.sourceAssetPath);
                    }
            Notes.Add("Packed source paths reported: " + packed.Count);
            if (packed.Count == 0) Notes.Add("Packed source details unavailable; use a detailed build report for final verification.");
            Notes.Add("Generated texture entries without source paths (e.g. atlases): " + generated);
            int retainedRemoved = 0, oversized = 0;
            foreach (var path in RemovedMaps.OrderBy(x => x))
                if (packed.Contains(path))
                {
                    retainedRemoved++;
                    Notes.Add("Removed material map still packed due to another reference or Resource: " + path);
                }
            string platform = PlatformName(report.summary.platform);
            foreach (string path in packed.OrderBy(x => x))
            {
                if (AssetImporter.GetAtPath(path) is TextureImporter importer &&
                    EffectiveLimit(importer, platform) > AuditLimit(path, importer, platform))
                {
                    oversized++;
                    Notes.Add("AUDIT: packed importer limit above configured policy: " + path);
                }
            }
            int nativeOversized = 0, checkedTextures = 0;
            foreach (string path in packedTextures.OrderBy(x => x))
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) &&
                    !path.StartsWith("Packages/", StringComparison.Ordinal)) continue;
                // Imported textures are observed while the build settings
                // remain applied. Native/embedded texture sizes are reported
                // separately: blindly resizing them can corrupt font atlases.
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                bool ordinary = importer != null;
                int limit = AuditLimit(path, importer, platform);
                foreach (var tex in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture>())
                {
                    if (!tex || (tex.width <= limit && tex.height <= limit)) continue;
                    if (ordinary) oversized++; else nativeOversized++;
                    Notes.Add("AUDIT: " + (ordinary ? "imported" : "native/embedded") + " texture " +
                        tex.width + "x" + tex.height + ": " + path + " / " + tex.name);
                }
                ReleaseAfterBatch(++checkedTextures);
            }
            foreach (string normal in JourneyPlayerNormalBuildPolicy.SelectedNormalTextures)
                Notes.Add((packed.Contains(normal) ? "PLAYER NORMAL PACKED: " : "PLAYER NORMAL not reported as packed: ") + normal);
            Notes.Add("Removed-map paths still packed: " + retainedRemoved + "; imported limit/dimension findings: " + oversized +
                "; native/embedded oversized textures: " + nativeOversized);
            Notes.Add("Generated textures, native font atlases, runtime textures and raw StreamingAssets are not ordinary TextureImporter files.");
            WriteReport();
            if (retainedRemoved > 0 || oversized > 0 || nativeOversized > 0)
                Debug.LogWarning("Journey texture audit: " + retainedRemoved + " removed-map paths still packed, " +
                    oversized + " imported limit/dimension findings, " + nativeOversized +
                    " native/embedded oversized textures. See " + ReportPath + " for exact paths.");
        }
        finally
        {
            Restore();
        }
    }

    private static void WriteReport() => File.WriteAllLines(ReportPath, Notes);
    private static void ReleaseAfterBatch(int count)
    {
        if (count % 16 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
    }

    private static void SaveAndBackup(UnityEngine.Object asset, string path)
    {
        AssetDatabase.SaveAssetIfDirty(asset);
        Backup(path);
    }

    private static void Backup(string path)
    {
        string copy = Path.Combine(Backups, path);
        if (File.Exists(copy)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(copy));
        File.Copy(path, copy + ".pending", true);
        File.Move(copy + ".pending", copy);
    }

    private static void Save(UnityEngine.Object asset)
    {
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
    }

    private static void Restore()
    {
        // Disable the build-only material import callback before restoring
        // any texture/material that might trigger a model dependency import.
        if (File.Exists(ModelMode)) File.Delete(ModelMode);
        RestoreResources();
        int restored = 0;
        if (Directory.Exists(Backups))
        {
            foreach (string file in Directory.GetFiles(Backups, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".pending", StringComparison.Ordinal)) continue;
                string path = file.Substring(Backups.Length + 1).Replace('\\', '/');
                File.Copy(file, path, true);
                string assetPath = path.EndsWith(".meta", StringComparison.Ordinal) ? path.Substring(0, path.Length - 5) : path;
                AssetDatabase.ImportAsset(assetPath, ReimportOptions);
                File.Delete(file);
                ReleaseAfterBatch(++restored);
            }
            Directory.Delete(Backups, true);
        }
        if (Directory.Exists(ModelMarkers))
        {
            foreach (string marker in Directory.GetFiles(ModelMarkers, "*.flag", SearchOption.AllDirectories))
            {
                string path = File.ReadAllText(marker);
                if (!string.IsNullOrEmpty(path)) AssetDatabase.ImportAsset(path, ReimportOptions);
                File.Delete(marker);
                ReleaseAfterBatch(++restored);
            }
            Directory.Delete(ModelMarkers, true);
        }
    }
}

// Both ModelImporter modes are supported. Very late ordering lets Unity/URP
// finish generating the material first. No callback changes an ordinary import.
internal sealed class JourneyBuildModelMaterialPostprocessor : AssetPostprocessor
{
    public override int GetPostprocessOrder() => 100000;
    private void OnPostprocessMaterial(Material material)
    {
        if (JourneyTextureBuildOptimization.IsModelStaged(assetPath))
            JourneyTextureBuildOptimization.StripImportedMaterial(material, assetPath);
    }
    private void OnPreprocessMaterialDescription(UnityEditor.AssetImporters.MaterialDescription description,
        Material material, AnimationClip[] animations)
    {
        if (JourneyTextureBuildOptimization.IsModelStaged(assetPath))
            JourneyTextureBuildOptimization.StripImportedMaterial(material, assetPath);
    }
    private void OnPostprocessModel(GameObject root)
    {
        if (!JourneyTextureBuildOptimization.IsModelStaged(assetPath)) return;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials)
                // Never edit external project materials during a model import.
                if (material && !EditorUtility.IsPersistent(material))
                    JourneyTextureBuildOptimization.StripImportedMaterial(material, assetPath);
    }
}
