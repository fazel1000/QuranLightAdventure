#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JourneyPitHazardSetup
{
    private const string SceneName = "First Grade of Elementary School";
    private const string ZoneName = "Journey Sheytan Pit Safety";
    private const string ExitName = "Verified Pit Escape";

    [MenuItem("Quran Kids/Player/Install Sheytan Pit Safety")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != SceneName) { Debug.LogError("Open " + SceneName + " first."); return; }

        // The visible scene has several objects containing 'Sheytan'. Only
        // the actual stone-target statue owns this specific script.
        var targets = All<JourneyStoneTower>(scene).Where(t => t.name == "Sheytan").ToArray();
        var combat = All<JourneyPlayerCombat>(scene).FirstOrDefault();
        if (targets.Length != 1 || !combat)
        { Debug.LogError("Expected one Sheytan stone-target statue and one player combat component."); return; }
        var target = targets[0].transform;
        Vector3 center = target.position;
        Terrain[] terrains = All<Terrain>(scene).Where(t => t.terrainData != null && t.isActiveAndEnabled).ToArray();
        bool measured = MeasurePit(terrains, center, out float radius, out float rim);
        if (!measured) Debug.LogWarning("Could not confirm the complete pit from Terrain data. Using a provisional radius and rim; verify the Scene view circles.");

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Install Sheytan pit safety");
        var zone = All<JourneyPitHazard>(scene).FirstOrDefault(p => p.statue == target || p.name == ZoneName);
        if (!zone)
        {
            var go = new GameObject(ZoneName);
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, "Create pit safety area");
            zone = Undo.AddComponent<JourneyPitHazard>(go);
        }
        Undo.RecordObjects(new UnityEngine.Object[] { zone, zone.transform }, "Configure pit safety");
        zone.transform.position = center;
        zone.combat = combat;
        zone.statue = target;
        zone.radius = radius;
        zone.rimHeight = rim;
        zone.respawnPadding = 3f;
        zone.secondsBeforeRevival = 2.5f;

        Physics.SyncTransforms();
        if (FindExit(terrains, center, zone.ExclusionRadius, rim, out Vector3 position))
        {
            Transform marker = zone.escapePoint ? zone.escapePoint : zone.transform.Find(ExitName);
            if (!marker)
            {
                var go = new GameObject(ExitName);
                Undo.RegisterCreatedObjectUndo(go, "Create pit exit marker");
                go.transform.SetParent(zone.transform, false);
                marker = go.transform;
            }
            Undo.RecordObject(marker, "Place verified escape");
            marker.position = position;
            Vector3 away = position - center; away.y = 0f;
            marker.rotation = Quaternion.LookRotation(away.normalized);
            zone.escapePoint = marker;
        }
        else
        {
            zone.escapePoint = null;
            Debug.LogWarning("No suitable exit marker was found; runtime uses the safe terrain search and original start fallback.");
        }
        EditorUtility.SetDirty(zone);
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = zone.gameObject;
        Debug.Log($"Sheytan pit: center {center:F2}, radius {radius:F1}m, rim Y={rim:F2}, exclusion {zone.ExclusionRadius:F1}m. Save the scene. Orange = pit, yellow = no-respawn boundary.", zone);
    }

    private static bool Ground(Terrain[] terrains, Vector3 position, out float y, out float slope)
    {
        y = float.NegativeInfinity; slope = 90f;
        foreach (var terrain in terrains)
        {
            Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
            float u = (position.x-origin.x)/size.x, v = (position.z-origin.z)/size.z;
            if (u<0f || u>1f || v<0f || v>1f) continue;
            float h = origin.y + terrain.terrainData.GetInterpolatedHeight(u,v);
            if (h <= y) continue;
            y=h; slope=terrain.terrainData.GetSteepness(u,v);
        }
        return !float.IsNegativeInfinity(y);
    }

    private static Vector3 Point(Vector3 center, float angle, float radius) =>
        center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;

    private static bool MeasurePit(Terrain[] terrains, Vector3 center, out float radius, out float rim)
    {
        // Provisional values from the authored statue's placement if the
        // terrain asset is unavailable. The real map is measured in Unity.
        radius = 26f; rim = center.y + 13f;
        var outside = new List<float>();
        var floor = new List<float>();
        for (int i=0; i<24; i++)
        {
            if (Ground(terrains, Point(center, i*15f, 3f), out float inner, out _)) floor.Add(inner);
            foreach (float r in new[]{44f,54f,64f})
                if (Ground(terrains, Point(center,i*15f,r),out float h,out _)) outside.Add(h);
        }
        if (outside.Count < 36 || floor.Count < 12) return false;
        outside.Sort(); floor.Sort();
        float plateau = outside[outside.Count/2], bottom = floor[floor.Count/2];
        float depth = plateau - bottom;
        if (depth < 3f) return false;
        rim = plateau - Mathf.Max(1.25f, depth*.12f);
        var edges = new List<float>();
        for (int i=0; i<48; i++)
        {
            int consecutive = 0;
            for (float r=4f; r<=72f; r+=2f)
            {
                if (Ground(terrains, Point(center,i*7.5f,r),out float h,out _) && h >= rim) consecutive++;
                else consecutive = 0;
                if (consecutive < 3) continue;
                edges.Add(r-4f); break;
            }
        }
        if (edges.Count < 36) return false;
        // Use the widest measured exit edge, with a small margin. Missing
        // angular data leaves a conservative larger radius instead of a hole.
        radius = Mathf.Max(15f, edges.Max() + 2f);
        if (edges.Count < 48) radius = Mathf.Max(radius, 32f);
        return true;
    }

    private static bool FindExit(Terrain[] terrains, Vector3 center, float radius, float rim, out Vector3 result)
    {
        result = center;
        float best = float.PositiveInfinity;
        for (float r=radius+5f; r<=radius+25f; r+=5f)
        {
            for (int i=0; i<32; i++)
            {
                Vector3 feet = Point(center, i*360f/32f, r);
                if (!Ground(terrains,feet,out float h,out float slope) || slope>22f || h<rim) continue;
                feet.y = h+.08f;
                if (Physics.CheckCapsule(feet+Vector3.up*.82f,feet+Vector3.up*1.76f,.62f,~0,QueryTriggerInteraction.Ignore)) continue;
                float score = slope + (r-radius)*.2f;
                if (score>=best) continue;
                best=score; result=feet;
            }
        }
        return !float.IsPositiveInfinity(best);
    }

    private static IEnumerable<T> All<T>(Scene scene) where T:Component =>
        scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));
}
#endif
