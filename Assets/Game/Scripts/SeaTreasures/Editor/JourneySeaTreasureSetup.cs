#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Non-destructive authoring workflow: generate three reusable miniature 3D
// prefab assets, then place any number in the scene through the menu or Project.
[InitializeOnLoad]
public static class JourneySeaTreasureSetup
{
    private const string Root = "Assets/Game/SeaTreasures";
    private const string SceneName = "First Grade of Elementary School";
    private static readonly string[] Names = { "Pearl of Light", "Ocean Star", "Noor Crystal" };

    static JourneySeaTreasureSetup()
    {
        EditorSceneManager.sceneSaving += EnsureSceneIds;
        EditorApplication.playModeStateChanged += EnsurePlayModeIds;
    }

    [MenuItem("Quran Kids/Sea Treasures/Build 3 Prefabs")]
    private static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("Exit Play Mode before building Sea Treasures."); return; }
        EnsureFolder(Root);
        for (int i = 0; i < Names.Length; i++) GetPrefab(i);
        AssetDatabase.SaveAssets();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(0));
        Debug.Log("Sea Treasures: Three prefabs available in Assets/Game/SeaTreasures. Drag into the ocean, or use one of the Place commands.");
    }

    [MenuItem("Quran Kids/Sea Treasures/Place Pearl of Light")]
    private static void PlacePearl() => Place(0);
    [MenuItem("Quran Kids/Sea Treasures/Place Ocean Star")]
    private static void PlaceStar() => Place(1);
    [MenuItem("Quran Kids/Sea Treasures/Place Noor Crystal")]
    private static void PlaceCrystal() => Place(2);

    private const float LargeSizeMultiplier = 5f;
    private const float GroundClearance = .025f;
    private const float LargeSpacing = 6f;

    [MenuItem("Quran Kids/Sea Treasures/Make All 5x and Snap to Terrain")]
    private static void UpgradeAndGroundAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("Exit Play Mode before changing Sea Treasures."); return; }
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.name != SceneName)
        { Debug.LogWarning("Open the First Grade of Elementary School scene first."); return; }

        var treasures = new List<JourneySeaTreasure>();
        foreach (var root in scene.GetRootGameObjects())
            treasures.AddRange(root.GetComponentsInChildren<JourneySeaTreasure>(true));
        var terrains = FindTerrains(scene);
        int scaled = 0, grounded = 0, missing = 0, dry = 0, crowded = 0;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Enlarge and ground sea treasures");
        // Upgrade scene instances first, before their source prefabs. Existing
        // per-instance scales are preserved and multiplied only once.
        foreach (var treasure in treasures)
        {
            if (Enlarge(treasure, true)) scaled++;
            if (SnapToTerrain(treasure, terrains, true))
            {
                grounded++;
                if (!IsUnderwaterPlacement(treasure.transform.position, scene)) dry++;
            }
            else missing++;
        }
        // Keep X/Z coordinates and claim IDs intact, even if an old grid is
        // now tight. Report rather than move or delete the user's treasures.
        for (int i = 0; i < treasures.Count; i++)
        {
            bool nearAnother = false;
            for (int j = 0; j < treasures.Count; j++)
            {
                if (i == j) continue;
                Vector3 d = treasures[i].transform.position - treasures[j].transform.position;
                if (d.x*d.x + d.z*d.z < LargeSpacing*LargeSpacing)
                { nearAnother = true; break; }
            }
            if (nearAnother) crowded++;
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);

        // Update the three reusable prefab assets too, so subsequent drags
        // are large. SavePrefabAsset via prefab contents preserves asset IDs,
        // definitions, custom materials, and scene prefab links.
        EnsureFolder(Root);
        for (int i = 0; i < Names.Length; i++)
        {
            string path = PrefabPath(i);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) { GetPrefab(i); continue; }
            var assetTreasure = asset.GetComponent<JourneySeaTreasure>();
            if (!assetTreasure || assetTreasure.LargeSizeApplied) continue;
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var item = contents.GetComponent<JourneySeaTreasure>();
                if (Enlarge(item, false)) PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Sea Treasures: " + scaled + " newly upgraded to 5x; " +
            grounded + " positioned on Terrain. All existing X/Z positions and collection IDs retained.");
        if (missing > 0) Debug.LogWarning(missing + " treasures have no Terrain under their existing X/Z. Their Y was left unchanged.");
        if (dry > 0) Debug.LogWarning(dry + " grounded treasures are not in deep enough water at their existing X/Z. They may need manual repositioning.");
        if (crowded > 0) Debug.LogWarning(crowded + " treasures are closer than 6 m to another treasure after resizing. Spread them manually if models overlap. No X/Z positions were modified.");
    }

    private static List<Terrain> FindTerrains(Scene scene)
    {
        var result = new List<Terrain>();
        foreach (var root in scene.GetRootGameObjects())
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(false))
                if (terrain.enabled && terrain.terrainData) result.Add(terrain);
        return result;
    }

    private static bool TerrainHeightAt(Vector3 position, List<Terrain> terrains, out float height)
    {
        height = float.NegativeInfinity;
        foreach (var terrain in terrains)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (position.x < origin.x || position.x > origin.x + size.x ||
                position.z < origin.z || position.z > origin.z + size.z) continue;
            height = Mathf.Max(height, terrain.SampleHeight(position) + origin.y);
        }
        return !float.IsNegativeInfinity(height);
    }

    private static bool IsUnderwaterPlacement(Vector3 position, Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var water in root.GetComponentsInChildren<JourneyWaterVolume>(true))
                if (water.IsUsable && water.ContainsWaterAt(position) &&
                    water.SurfaceY - position.y >= 3.1f) return true;
        return false;
    }

    private static bool Enlarge(JourneySeaTreasure item, bool recordUndo)
    {
        if (!item || item.LargeSizeApplied || !item.visual) return false;
        var trigger = item.GetComponent<SphereCollider>();
        if (recordUndo)
        {
            Undo.RecordObject(item, "Enlarge Sea Treasure");
            Undo.RecordObject(item.visual, "Enlarge Treasure Visual");
            if (trigger) Undo.RecordObject(trigger, "Enlarge Treasure Click Collider");
        }
        // Enlarge the artwork and its actual picking volume, not the root:
        // the root remains the same fixed 2-metre interaction origin and the
        // +100 reward effect retains normal readable scale.
        item.visual.localScale *= LargeSizeMultiplier;
        if (trigger)
        {
            trigger.radius *= LargeSizeMultiplier;
            trigger.center *= LargeSizeMultiplier;
            trigger.isTrigger = true;
        }
        item.bobHeight = 0f;
        item.MarkLargeSizeApplied();
        Record(item);
        Record(item.visual);
        if (trigger) Record(trigger);
        return true;
    }

    private static void Record(UnityEngine.Object target)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        EditorUtility.SetDirty(target);
    }

    private static bool SnapToTerrain(JourneySeaTreasure item, List<Terrain> terrains, bool recordUndo)
    {
        if (!item || !item.visual || !TerrainHeightAt(item.transform.position, terrains, out float ground)) return false;
        Vector3 position = item.transform.position;
        // Never change X or Z, nor any scale or identity during grounding.
        if (recordUndo) { Undo.RecordObject(item.transform, "Ground Sea Treasure"); Undo.RecordObject(item.visual, "Ground Treasure Art"); }
        position.y = ground;
        item.transform.position = position;
        float bottom = float.PositiveInfinity;
        foreach (var renderer in item.visual.GetComponentsInChildren<Renderer>(true))
            bottom = Mathf.Min(bottom, renderer.bounds.min.y);
        if (!float.IsPositiveInfinity(bottom))
        {
            // Place the model's lowest rendered point just above the sampled
            // surface, including designs whose local origin is above the base.
            // World-space delta is converted by Transform.position and remains
            // correct under a scaled batch parent. Repeating is idempotent.
            Vector3 visualPosition = item.visual.position;
            visualPosition.y += ground + GroundClearance - bottom;
            item.visual.position = visualPosition;
        }
        Record(item.transform);
        Record(item.visual);
        return true;
    }

    private static bool PlaceLargeOnTerrain(JourneySeaTreasure item, List<Terrain> terrains)
    {
        Enlarge(item, true);
        return SnapToTerrain(item, terrains, true);
    }

    private const string BatchName = "Sea Treasures - L (60)";
    private const int BatchColumns = 10;
    private const int BatchRows = 6;
    private const float BatchSpacing = LargeSpacing;

    [MenuItem("Quran Kids/Sea Treasures/Place 60 at L")]
    private static void PlaceSixtyAtL()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("Exit Play Mode before placing Sea Treasures."); return; }

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.name != SceneName)
        { Debug.LogWarning("Open the First Grade of Elementary School scene first."); return; }

        // L is a designer-created scene object. Never edit its transform or
        // parent the prizes to its possibly scaled or inactive hierarchy.
        var anchors = new List<Transform>();
        var volumes = new List<JourneyWaterVolume>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == BatchName)
            {
                Selection.activeGameObject = root;
                Debug.LogWarning("The L treasure batch already exists; no duplicates created.", root);
                return;
            }
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == "L") anchors.Add(child);
            foreach (var volume in root.GetComponentsInChildren<JourneyWaterVolume>(true))
                if (volume.IsUsable) volumes.Add(volume);
        }

        Transform anchor = null;
        if (anchors.Count == 1) anchor = anchors[0];
        else if (Selection.activeTransform != null && anchors.Contains(Selection.activeTransform))
            anchor = Selection.activeTransform;
        if (anchor == null)
        {
            Debug.LogWarning(anchors.Count == 0
                ? "No GameObject named L was found in the active scene."
                : "Multiple GameObjects named L were found. Select the intended L and run the command again.");
            return;
        }

        var terrains = FindTerrains(scene);
        // Preflight all 60 grounded positions before creating anything.
        for (int row = 0; row < BatchRows; row++)
            for (int column = 0; column < BatchColumns; column++)
            {
                Vector3 p = anchor.position + new Vector3(
                    (column - (BatchColumns - 1) * .5f) * BatchSpacing, 0,
                    (row - (BatchRows - 1) * .5f) * BatchSpacing);
                if (!TerrainHeightAt(p, terrains, out float ground))
                { Debug.LogWarning("The larger 6 m grid needs Terrain at each position. Move L, then try again.", anchor); return; }
                p.y = ground;
                if (!IsUnderwaterPlacement(p, scene))
                { Debug.LogWarning("The larger grid requires at least 3.1 m of sea depth at every position. Move L to deeper open water.", anchor); return; }
            }

        // Build or reuse exactly the same three prefabs as the single-item
        // placement commands. All instances retain independent claim IDs.
        EnsureFolder(Root);
        var prefabs = new GameObject[Names.Length];
        for (int kind = 0; kind < Names.Length; kind++)
        {
            prefabs[kind] = GetPrefab(kind);
            if (!prefabs[kind] || !prefabs[kind].GetComponent<JourneySeaTreasure>())
            { Debug.LogError("Sea Treasures: required prefab is missing or invalid: " + Names[kind]); return; }
        }
        AssetDatabase.SaveAssets();

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Place 60 Sea Treasures at L");
        GameObject batch = null;
        int outsideWater = 0;
        var counts = new int[Names.Length];
        try
        {
            batch = new GameObject(BatchName);
            Undo.RegisterCreatedObjectUndo(batch, "Create L treasure batch");
            SceneManager.MoveGameObjectToScene(batch, scene);
            batch.transform.position = anchor.position;

            // Interleaved 10 x 6 formation, centered on L's X/Z and grounded.
            // Six-metre spacing suits the enlarged geometry and triggers.
            for (int row = 0; row < BatchRows; row++)
                for (int column = 0; column < BatchColumns; column++)
                {
                    int kind = (row * BatchColumns + column) % Names.Length;
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[kind], scene);
                    if (!instance) throw new InvalidOperationException("Failed to instantiate " + Names[kind]);
                    Undo.RegisterCreatedObjectUndo(instance, "Create Sea Treasure");
                    Undo.SetTransformParent(instance.transform, batch.transform, "Group Sea Treasure");
                    instance.name = Names[kind] + " " + (++counts[kind]).ToString("00");
                    instance.transform.localPosition = new Vector3(
                        (column - (BatchColumns - 1) * .5f) * BatchSpacing,
                        0f, (row - (BatchRows - 1) * .5f) * BatchSpacing);
                    instance.transform.localRotation = Quaternion.identity;
                    var treasure = instance.GetComponent<JourneySeaTreasure>();
                    if (!PlaceLargeOnTerrain(treasure, terrains)) throw new InvalidOperationException("No Terrain beneath grid treasure.");
                    Undo.RecordObject(treasure, "Assign unique treasure ID");
                    treasure.SetEditorId(Guid.NewGuid().ToString("N"));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                    EditorUtility.SetDirty(treasure);

                    bool wet = false;
                    foreach (var volume in volumes)
                        if (volume.ContainsWaterAt(instance.transform.position)) { wet = true; break; }
                    if (!wet) outsideWater++;
                }
            Undo.CollapseUndoOperations(undoGroup);
        }
        catch (Exception exception)
        {
            Undo.RevertAllDownToGroup(undoGroup);
            Debug.LogException(exception);
            return;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = batch;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log("Created 60 Sea Treasures at L: 20 Pearl of Light, 20 Ocean Star, 20 Noor Crystal. "
            + "Move the entire batch or its individual children, then save the scene.", batch);
        if (outsideWater > 0)
            Debug.LogWarning(outsideWater + " of the 60 treasures are outside a configured water volume. "
                + "Move the batch or individual children underwater before playing. Treasures on land cannot award points.", batch);
    }

    private static void Place(int kind)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.name != SceneName)
        { Debug.LogWarning("Open the First Grade of Elementary School scene first."); return; }
        EnsureFolder(Root);
        GameObject prefab = GetPrefab(kind);
        if (!prefab) return;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(instance, "Place Sea Treasure");
        instance.name = Names[kind];

        // Start at the scene view pivot; if the pivot is on dry ground, move
        // to the nearest configured sea volume, a few metres below the surface.
        Vector3 position = SceneView.lastActiveSceneView != null
            ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        Vector3 candidate = position;
        float nearest = float.PositiveInfinity;
        bool inside = false;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (var volume in root.GetComponentsInChildren<JourneyWaterVolume>(true))
            {
                if (!volume.IsUsable) continue;
                if (volume.ContainsWaterAt(position)) { inside = true; break; }
                var bounds = volume.Region.bounds;
                Vector3 p = bounds.ClosestPoint(new Vector3(position.x, volume.SurfaceY - 2f, position.z));
                // Clamp in the volume's own horizontal coordinate system.
                Vector3 local = volume.transform.InverseTransformPoint(p) - volume.Region.center;
                Vector3 half = volume.Region.size * .5f;
                local.x = Mathf.Clamp(local.x, -half.x * .96f, half.x * .96f);
                local.z = Mathf.Clamp(local.z, -half.z * .96f, half.z * .96f);
                p = volume.transform.TransformPoint(local + volume.Region.center);
                p.y = Mathf.Clamp(volume.SurfaceY - 2f, bounds.min.y + .2f, volume.SurfaceY - .1f);
                float distance = (p - position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; candidate = p; }
            }
        instance.transform.position = inside ? position : candidate;
        var treasure = instance.GetComponent<JourneySeaTreasure>();
        if (!PlaceLargeOnTerrain(treasure, FindTerrains(scene)))
        {
            Debug.LogWarning("No Terrain beneath this placement. Move the Scene pivot over the seabed, then retry.");
            Undo.DestroyObjectImmediate(instance); return;
        }
        if (!IsUnderwaterPlacement(instance.transform.position, scene))
            Debug.LogWarning("The selected Terrain point is dry or shallow; move the treasure to a deeper seabed location.", instance);
        treasure.SetEditorId(Guid.NewGuid().ToString("N"));
        PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
        EditorUtility.SetDirty(treasure);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = instance;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log("Sea Treasure placed. Move it underwater with the Transform position; save the scene. The cyan gizmo is its strict 2 metre collection radius.", instance);
    }

    private const string ScatterName = "Sea Treasures - L (30 Random)";
    private const int ScatterCount = 30;
    private const float ScatterRadius = 29.8f; // Strictly less than 30 m in 3D.
    private const float ScatterSeparation = LargeSpacing;

    [MenuItem("Quran Kids/Sea Treasures/Scatter 30 Random near L")]
    private static void ScatterThirtyAtL()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogWarning("Exit Play Mode before scattering Sea Treasures."); return; }

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.name != SceneName)
        { Debug.LogWarning("Open the First Grade of Elementary School scene first."); return; }

        var anchors = new List<Transform>();
        var volumes = new List<JourneyWaterVolume>();
        var occupied = new List<Vector3>();
        var terrains = new List<Terrain>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == ScatterName)
            {
                Selection.activeGameObject = root;
                Debug.LogWarning("The random L batch already exists; no duplicates created.", root);
                return;
            }
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == "L") anchors.Add(child);
            foreach (var volume in root.GetComponentsInChildren<JourneyWaterVolume>(true))
                if (volume.IsUsable) volumes.Add(volume);
            foreach (var treasure in root.GetComponentsInChildren<JourneySeaTreasure>(true))
                occupied.Add(treasure.transform.position);
            foreach (var terrain in root.GetComponentsInChildren<Terrain>(false))
                if (terrain.enabled && terrain.terrainData) terrains.Add(terrain);
        }

        Transform anchor = anchors.Count == 1 ? anchors[0] :
            anchors.Contains(Selection.activeTransform) ? Selection.activeTransform : null;
        if (!anchor)
        {
            Debug.LogWarning(anchors.Count == 0 ? "No GameObject named L found." :
                "Select the intended GameObject named L and run the command again.");
            return;
        }
        if (volumes.Count == 0)
        { Debug.LogError("No active JourneyWaterVolume is configured in this scene."); return; }

        // Uniform-area random samples in the XZ disk, with small depth
        // variation. Reject points beyond the 3D radius, on land, intersecting
        // solid colliders, or too close to any earlier/new treasure.
        var random = new System.Random();
        var positions = new List<Vector3>(ScatterCount);
        Vector3 center = anchor.position;
        Physics.SyncTransforms();
        const int maxAttempts = 18000;
        for (int attempt = 0; attempt < maxAttempts && positions.Count < ScatterCount; attempt++)
        {
            float angle = (float)(random.NextDouble() * 2.0 * Math.PI);
            float radius = ScatterRadius * Mathf.Sqrt((float)random.NextDouble());
            Vector3 point = center + new Vector3(Mathf.Cos(angle) * radius,
                0f, Mathf.Sin(angle) * radius);
            if (!TerrainHeightAt(point, terrains, out float ground)) continue;
            point.y = ground;
            foreach (var volume in volumes)
            {
                if (!volume.ContainsHorizontal(point, 2.9f)) continue;
                if (!volume.ContainsWaterAt(point) || volume.SurfaceY - ground < 3.1f) continue;
                Vector3 candidate = point;
                if ((candidate - center).sqrMagnitude >= ScatterRadius * ScatterRadius ||
                    !volume.ContainsWaterAt(candidate)) continue;
                bool tooClose = false;
                foreach (Vector3 other in occupied)
                {
                    float dx = candidate.x - other.x, dz = candidate.z - other.z;
                    if (dx * dx + dz * dz < ScatterSeparation * ScatterSeparation)
                    { tooClose = true; break; }
                }
                // Do not test a sphere through the seabed: grounding is deliberate.
                // Clearance above terrain still avoids solid obstacles.
                if (tooClose || Physics.CheckSphere(candidate + Vector3.up * 3.1f, 2.55f,
                    ~0, QueryTriggerInteraction.Ignore)) continue;
                positions.Add(candidate);
                occupied.Add(candidate);
                break;
            }
        }
        if (positions.Count != ScatterCount)
        {
            Debug.LogWarning("Only " + positions.Count + " safe positions were found near L. "
                + "No partial batch was created. Move L toward open water and try again.", anchor);
            return;
        }

        EnsureFolder(Root);
        var prefabs = new GameObject[Names.Length];
        for (int kind = 0; kind < Names.Length; kind++)
        {
            prefabs[kind] = GetPrefab(kind);
            if (!prefabs[kind] || !prefabs[kind].GetComponent<JourneySeaTreasure>())
            { Debug.LogError("Missing or invalid sea treasure prefab: " + Names[kind]); return; }
        }
        AssetDatabase.SaveAssets();

        // Exactly 10 of each model; shuffle their assignment independently
        // of the random positions so the three kinds are intermingled.
        var kinds = new List<int>(ScatterCount);
        for (int i = 0; i < ScatterCount; i++) kinds.Add(i % Names.Length);
        for (int i = kinds.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            int kind = kinds[i]; kinds[i] = kinds[j]; kinds[j] = kind;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Scatter 30 Sea Treasures near L");
        GameObject batch = null;
        var counts = new int[Names.Length];
        try
        {
            batch = new GameObject(ScatterName);
            Undo.RegisterCreatedObjectUndo(batch, "Create random sea treasure group");
            SceneManager.MoveGameObjectToScene(batch, scene);
            batch.transform.position = center;
            for (int i = 0; i < ScatterCount; i++)
            {
                int kind = kinds[i];
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[kind], scene);
                if (!instance) throw new InvalidOperationException("Failed to instantiate " + Names[kind]);
                Undo.RegisterCreatedObjectUndo(instance, "Create random sea treasure");
                Undo.SetTransformParent(instance.transform, batch.transform, "Group random sea treasure");
                instance.name = Names[kind] + " " + (++counts[kind]).ToString("00");
                instance.transform.position = positions[i];
                instance.transform.rotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                var treasure = instance.GetComponent<JourneySeaTreasure>();
                if (!PlaceLargeOnTerrain(treasure, terrains)) throw new InvalidOperationException("No Terrain beneath scatter treasure.");
                Undo.RecordObject(treasure, "Assign unique treasure ID");
                treasure.SetEditorId(Guid.NewGuid().ToString("N"));
                PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                EditorUtility.SetDirty(treasure);
            }
            Undo.CollapseUndoOperations(undoGroup);
        }
        catch (Exception exception)
        {
            Undo.RevertAllDownToGroup(undoGroup);
            Debug.LogException(exception);
            return;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = batch;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log("Scattered 30 sea treasures near L: 10 of each model, strictly within 30 m. "
            + "Previous treasures are unchanged. Save the scene to keep the layout.", batch);
    }

    private static void EnsurePlayModeIds(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode) return;
        for (int i = 0; i < SceneManager.sceneCount; i++) EnsureIds(SceneManager.GetSceneAt(i));
    }

    // Dragging or duplicating a prefab is supported. Preserve previous IDs and
    // assign new IDs only to additional instances, never reset existing rewards.
    private static void EnsureSceneIds(Scene scene, string path) => EnsureIds(scene);
    private static void EnsureIds(Scene scene)
    {
        if (!scene.isLoaded || scene.name != SceneName) return;
        var used = new HashSet<string>();
        bool changed = false;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var treasure in root.GetComponentsInChildren<JourneySeaTreasure>(true))
            {
                if (!string.IsNullOrEmpty(treasure.CollectibleId) && used.Add(treasure.CollectibleId)) continue;
                Enlarge(treasure, false);
                if (!SnapToTerrain(treasure, FindTerrains(scene), false))
                    Debug.LogWarning("No Terrain under this new Sea Treasure; move it over the seabed and rerun Make All 5x and Snap to Terrain.", treasure);
                string id = Guid.NewGuid().ToString("N");
                treasure.SetEditorId(id); used.Add(id);
                PrefabUtility.RecordPrefabInstancePropertyModifications(treasure);
                EditorUtility.SetDirty(treasure); changed = true;
            }
        if (changed) EditorSceneManager.MarkSceneDirty(scene);
    }

    // Intentionally explicit single-item reset, not a global wallet reset.
    [MenuItem("Quran Kids/Sea Treasures/Reset Selected Treasure (Editor Test)")]
    private static void ResetSelected()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var item = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<JourneySeaTreasure>() : null;
        if (!item || string.IsNullOrEmpty(item.CollectibleId)) return;
        PlayerPrefs.DeleteKey(JourneyPlayProgress.Key(item.gameObject.scene, "SeaTreasure." + item.CollectibleId));
        PlayerPrefs.Save();
        Debug.Log("Selected treasure claim reset for the next Play Mode test. Wallet was not changed.", item);
    }

    private static string PrefabPath(int kind) => Root + "/" + Names[kind] + ".prefab";
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\','/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    private static GameObject GetPrefab(int kind)
    {
        string path = PrefabPath(kind);
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing; // Don't overwrite designer edits.
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        if (!shader) { Debug.LogError("Sea Treasures: No URP/Lit or Standard shader available."); return null; }

        Material shell = Mat("Ocean shell", shader, new Color(.10f,.45f,.48f), .22f,.70f, new Color(.015f,.07f,.07f));
        Material shellInterior = Mat("Warm shell", shader, new Color(.95f,.61f,.38f), .19f,.60f, new Color(.07f,.025f,.012f));
        Material gold = Mat("Sun gold", shader, new Color(.95f,.62f,.14f), .52f,.63f, new Color(.21f,.09f,.012f));
        Material turquoise = Mat("Noor turquoise", shader, new Color(.10f,.76f,.83f), .25f,.76f, new Color(.13f,.8f,.9f) * .8f);
        Material pearl = Mat("Pearl glow", shader, new Color(.95f,.98f,.90f), .17f,.83f, new Color(.65f,.85f,.72f));
        Material stone = Mat("Blue sea stone", shader, new Color(.11f,.19f,.23f), .17f,.35f, new Color(.005f,.012f,.02f));

        var root = new GameObject(Names[kind]);
        root.layer = 2;  // Ignore Raycast layer: no interference with existing aiming/picking systems.
        var pick = root.AddComponent<SphereCollider>();
        pick.isTrigger = true; pick.radius = .58f; pick.center = Vector3.up * .13f;
        var visual = new GameObject("Treasure Visual").transform;
        visual.SetParent(root.transform, false);
        var component = root.AddComponent<JourneySeaTreasure>();
        component.visual = visual; component.sparkleMaterial = pearl;
        component.rotationPerSecond = kind == 0 ? 13f : 20f;

        // A shared ring and tiny lights give all three prizes a familiar visual
        // vocabulary, while their silhouettes remain individually recognizable.
        Mesh torus = MeshAsset("Halo", () => Torus(.40f, .017f));
        Model(visual, "Gold halo", torus, gold, new Vector3(0,.09f,0), Vector3.one, Quaternion.identity);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            Sphere(visual, "Halo jewel", turquoise, new Vector3(Mathf.Cos(a)*.40f,.09f,Mathf.Sin(a)*.40f), Vector3.one*.05f);
        }

        if (kind == 0)
        {
            Mesh fan = MeshAsset("Scallop", Scallop);
            var position = new Vector3(0,.065f,-.21f);
            Model(visual,"Lower natural shell",fan,shell,position,new Vector3(1,.80f,1),Quaternion.Euler(6,0,0));
            Model(visual,"Iridescent inner shell",fan,shellInterior,position+Vector3.up*.015f,new Vector3(.9f,.72f,.91f),Quaternion.Euler(4,0,0));
            Model(visual,"Raised shell",fan,shell,position,Vector3.one,Quaternion.Euler(-72,0,0));
            Model(visual,"Coral lining",fan,shellInterior,position+Vector3.forward*.010f,Vector3.one*.91f,Quaternion.Euler(-70,0,0));
            Sphere(visual,"Luminous pearl",pearl,new Vector3(0,.22f,.09f),Vector3.one*.28f);
            Model(visual,"Pearl setting",torus,gold,new Vector3(0,.155f,.09f),Vector3.one*.38f,Quaternion.identity);
        }
        else if (kind == 1)
        {
            Mesh star = MeshAsset("Five point jewel",Star);
            Model(visual,"Golden star",star,gold,new Vector3(0,.25f,0),Vector3.one,Quaternion.Euler(90,0,0));
            Model(visual,"Blue enamel star",star,turquoise,new Vector3(0,.25f,-.06f),new Vector3(.75f,.75f,.75f),Quaternion.Euler(90,0,0));
            Sphere(visual,"Center gem",pearl,new Vector3(0,.25f,-.10f),Vector3.one*.15f);
        }
        else
        {
            Mesh crystal = MeshAsset("Faceted crystal",Crystal);
            Cylinder(visual,"Stone base",stone,new Vector3(0,.07f,0),new Vector3(.47f,.055f,.47f));
            Cylinder(visual,"Gold collar",gold,new Vector3(0,.135f,0),new Vector3(.36f,.023f,.36f));
            Model(visual,"Heart of light",crystal,turquoise,new Vector3(0,.32f,0),new Vector3(.85f,1.05f,.85f),Quaternion.identity);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f;
                var r = Quaternion.Euler(0,a,0);
                Model(visual,"Companion crystal",crystal,i==1?pearl:turquoise,
                    r*new Vector3(.16f,.21f,0),new Vector3(.50f,.59f,.50f),r*Quaternion.Euler(0,0,-23));
            }
        }
        Enlarge(component, false);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root,path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static Material Mat(string name, Shader shader, Color color, float metal, float smooth, Color emission)
    {
        string path = Root + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
        if (m.HasProperty("_Color")) m.SetColor("_Color",color);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic",metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness",smooth);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull",0);
        if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor",emission); }
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        AssetDatabase.CreateAsset(m,path); return m;
    }
    private static Mesh MeshAsset(string name, Func<Mesh> create)
    {
        string p = Root + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(p);
        if (mesh) return mesh;
        mesh = create(); mesh.name=name; AssetDatabase.CreateAsset(mesh,p); return mesh;
    }
    private static void Model(Transform parent,string name,Mesh mesh,Material mat,Vector3 p,Vector3 scale,Quaternion r)
    {
        var g=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(parent,false); g.transform.localPosition=p;g.transform.localScale=scale;g.transform.localRotation=r;
        g.GetComponent<MeshFilter>().sharedMesh=mesh;g.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    private static void Sphere(Transform parent,string name,Material mat,Vector3 p,Vector3 scale) =>
        Primitive(parent,name,PrimitiveType.Sphere,mat,p,scale);
    private static void Cylinder(Transform parent,string name,Material mat,Vector3 p,Vector3 scale) =>
        Primitive(parent,name,PrimitiveType.Cylinder,mat,p,scale);
    private static void Primitive(Transform parent,string name,PrimitiveType type,Material mat,Vector3 p,Vector3 scale)
    {
        var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent,false);
        g.transform.localPosition=p;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=mat;
        UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
    }
    private static Mesh Surface(List<Vector3> v,List<int> t)
    {
        var mesh=new Mesh();mesh.SetVertices(v);mesh.SetTriangles(t,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
    }
    private static Mesh Torus(float radius,float wire)
    {
        const int n=48,m=8;var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<n;i++)for(int j=0;j<m;j++)
        {
            float a=i*2*Mathf.PI/n,b=j*2*Mathf.PI/m;
            float r=radius+wire*Mathf.Cos(b);
            v.Add(new Vector3(Mathf.Cos(a)*r,wire*Mathf.Sin(b),Mathf.Sin(a)*r));
        }
        for(int i=0;i<n;i++)for(int j=0;j<m;j++)
        {
            int a=i*m+j,b=((i+1)%n)*m+j,c=((i+1)%n)*m+(j+1)%m,d=i*m+(j+1)%m;
            t.AddRange(new[]{a,c,b,a,d,c});
        }
        return Surface(v,t);
    }
    private static Mesh Scallop()
    {
        const int n=48,m=12;var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<=m;i++)for(int j=0;j<=n;j++)
        {
            float u=(float)i/m, a=Mathf.Lerp(-1.43f,1.43f,(float)j/n);
            float flute=.5f+.5f*Mathf.Cos(a*23f);
            float r=(.015f+.50f*u) * (1f+.055f*flute*u);
            float x=Mathf.Sin(a)*r*.88f,z=Mathf.Cos(a)*r;
            float y=.105f*Mathf.Sin(Mathf.PI*u*.87f)*(1f+.17f*flute);
            v.Add(new Vector3(x,y,z));
        }
        for(int i=0;i<m;i++)for(int j=0;j<n;j++)
        {
            int a=i*(n+1)+j,b=(i+1)*(n+1)+j,c=b+1,d=a+1;
            t.AddRange(new[]{a,b,c,a,c,d});
        }
        return Surface(v,t);
    }
    private static Mesh Star()
    {
        var v=new List<Vector3>();var t=new List<int>();
        // Five pointed raised gem with a bevel, in its local XZ plane.
        v.Add(new Vector3(0,.08f,0));v.Add(new Vector3(0,-.045f,0));
        for(int i=0;i<10;i++)
        {
            float a=i*Mathf.PI/5f,r=(i%2==0?.33f:.15f);
            v.Add(new Vector3(Mathf.Sin(a)*r,.015f,Mathf.Cos(a)*r));
        }
        for(int i=0;i<10;i++)
        {
            int a=2+i,b=2+(i+1)%10;t.AddRange(new[]{0,a,b,1,b,a});
        }
        return Surface(v,t);
    }
    private static Mesh Crystal()
    {
        // Flat facets: vertices are independent per face, producing clean facets
        // instead of the rounded shading of a subdivided sphere.
        var v=new List<Vector3>();var t=new List<int>();
        for(int i=0;i<6;i++)
        {
            float a=i*Mathf.PI/3,b=(i+1)*Mathf.PI/3;
            Vector3 l0=new Vector3(Mathf.Cos(a)*.10f,-.17f,Mathf.Sin(a)*.10f);
            Vector3 l1=new Vector3(Mathf.Cos(b)*.10f,-.17f,Mathf.Sin(b)*.10f);
            Vector3 u0=l0+Vector3.up*.27f,u1=l1+Vector3.up*.27f;
            int k=v.Count;v.AddRange(new[]{l0,l1,u1,u0});t.AddRange(new[]{k,k+2,k+1,k,k+3,k+2});
            k=v.Count;v.AddRange(new[]{u0,u1,new Vector3(.018f,.29f,0)});t.AddRange(new[]{k,k+2,k+1});
            k=v.Count;v.AddRange(new[]{l0,l1,new Vector3(0,-.21f,0)});t.AddRange(new[]{k,k+1,k+2});
        }
        return Surface(v,t);
    }
}
#endif
