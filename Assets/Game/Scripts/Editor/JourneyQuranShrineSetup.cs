using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds a reusable, low-poly ornamental Quran pedestal prefab; places four
/// separate stationary copies under the four rotating readers in the existing scene.
/// It never changes the Quran meshes, transforms, materials, colliders or scripts.
/// </summary>
public static class JourneyQuranShrineSetup
{
    private const string SceneName = "First Grade of Elementary School";
    private const string Folder = "Assets/Game/QuranShrines";
    private const string Art = Folder + "/Generated";
    private const string PrefabPath = Art + "/Quran Shrine.prefab";
    private const string ContainerName = "Journey Quran Shrines";

    [MenuItem("Quran Kids/Quran Shrines/Build Reusable Prefab")]
    public static void BuildPrefabMenu()
    {
        if (!CheckEditMode()) return;
        var prefab = GetOrBuildPrefab();
        if (prefab) { Selection.activeObject = prefab; EditorGUIUtility.PingObject(prefab); }
    }

    [MenuItem("Quran Kids/Quran Shrines/Build and Place Four Shrines")]
    public static void PlaceFour()
    {
        if (!CheckEditMode()) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != SceneName)
        {
            EditorUtility.DisplayDialog("Quran Shrines", "Open " + SceneName + " first.", "OK");
            return;
        }

        var books = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<JourneyQuranReader>(true))
            .Where(b => b.gameObject.activeInHierarchy).OrderBy(b => b.name.Trim()).ToArray();
        if (books.Length != 4)
        {
            Debug.LogError("Quran Shrines: expected four active JourneyQuranReader components, found " + books.Length);
            return;
        }

        Physics.SyncTransforms();
        var fits = new Fit[books.Length];
        for (int i = 0; i < books.Length; i++)
        {
            if (!TryFit(books[i], out fits[i]))
            {
                Debug.LogError("Quran Shrines: unable to fit the ground under " + books[i].name +
                    ". The scene is unchanged. Check that the Quran has a mesh and stands above solid ground.", books[i]);
                return;
            }
        }
        GameObject prefab = GetOrBuildPrefab();
        if (!prefab) return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Place four Quran shrines");
        GameObject container = scene.GetRootGameObjects().FirstOrDefault(g => g.name == ContainerName);
        if (!container)
        {
            container = new GameObject(ContainerName);
            SceneManager.MoveGameObjectToScene(container, scene);
            Undo.RegisterCreatedObjectUndo(container, "Create shrine container");
        }

        var existing = container.GetComponentsInChildren<JourneyQuranShrine>(true);
        for (int i = 0; i < books.Length; ++i)
        {
            var book = books[i];
            JourneyQuranShrine shrine = existing.FirstOrDefault(s => s.reader == book);
            if (!shrine)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container.transform);
                Undo.RegisterCreatedObjectUndo(instance, "Place Quran shrine");
                shrine = instance.GetComponent<JourneyQuranShrine>();
            }

            Undo.RecordObjects(new UnityEngine.Object[] { shrine, shrine.transform, shrine.gameObject,
                shrine.stoneRoot, shrine.effectsRoot, shrine.groundGlow, shrine.lightVeil }, "Fit shrine beneath book");
            shrine.name = "Shrine - " + book.name.Trim();
            shrine.reader = book;
            shrine.transform.SetPositionAndRotation(fits[i].ground, Quaternion.identity);
            // Preserve the artist's per-shrine Scale when realigning existing copies.
            shrine.stoneRoot.localScale = new Vector3(fits[i].radius, fits[i].height, fits[i].radius);
            shrine.effectsRoot.localPosition = new Vector3(0f, fits[i].height + 0.015f, 0f);
            shrine.effectsRoot.localScale = new Vector3(fits[i].radius, 1f, fits[i].radius);
            shrine.groundGlow.localPosition = new Vector3(0f, -fits[i].height + .012f, 0f);
            shrine.lightVeil.localScale = new Vector3(1f, fits[i].veilHeight, 1f);
            foreach (UnityEngine.Object changed in new UnityEngine.Object[] { shrine, shrine.transform, shrine.gameObject,
                shrine.stoneRoot, shrine.effectsRoot, shrine.groundGlow, shrine.lightVeil })
                PrefabUtility.RecordPrefabInstancePropertyModifications(changed);
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene); // User can inspect before saving.
        Selection.activeGameObject = container;
        Debug.Log("Quran Shrines: fitted four decorative platforms. Existing book interaction and rotation are untouched. Save the scene.", container);
    }

    private static bool CheckEditMode()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode) return true;
        Debug.LogWarning("Quran Shrines: exit Play Mode before building or placing assets.");
        return false;
    }

    private struct Fit
    {
        public Vector3 ground;
        public float radius, height, veilHeight;
    }

    private static bool TryFit(JourneyQuranReader book, out Fit fit)
    {
        fit = default;
        var filter = book.GetComponent<MeshFilter>();
        if (!filter || !filter.sharedMesh) return false;
        Bounds local = filter.sharedMesh.bounds;
        Vector3 pivot = book.transform.position;
        float lowest = float.PositiveInfinity, highest = float.NegativeInfinity, sweep = 0f;
        // The book rotates about world Y. Its radial sweep and lowest Y stay
        // constant even while it spins, so a stationary base always fits.
        for (int i = 0; i < 8; ++i)
        {
            Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3(
                (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 world = book.transform.TransformPoint(corner);
            lowest = Mathf.Min(lowest, world.y);
            highest = Mathf.Max(highest, world.y);
            Vector2 xy = new Vector2(world.x - pivot.x, world.z - pivot.z);
            sweep = Mathf.Max(sweep, xy.magnitude);
        }

        float floor = float.NegativeInfinity;
        // Raycast down from just below the lowest corner, ignoring the book
        // and any unrelated trigger volumes. Prefer the highest walkable hit.
        Vector3 origin = new Vector3(pivot.x, lowest + 0.10f, pivot.z);
        foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 15f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform == book.transform || hit.transform.IsChildOf(book.transform) || hit.normal.y < .55f) continue;
            if (hit.point.y > lowest + .05f) continue;
            floor = Mathf.Max(floor, hit.point.y);
        }
        // Terrain sampling also works if an editor collider was disabled.
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain.gameObject.scene != book.gameObject.scene || !terrain.terrainData) continue;
            Vector3 p = terrain.transform.position, size = terrain.terrainData.size;
            if (pivot.x < p.x || pivot.z < p.z || pivot.x > p.x + size.x || pivot.z > p.z + size.z) continue;
            float y = terrain.SampleHeight(pivot) + p.y;
            if (y <= lowest + .05f && y >= lowest - 15f) floor = Mathf.Max(floor, y);
        }
        if (!float.IsFinite(floor)) return false;

        float gap = lowest - floor;
        // The stone top never consumes more than approximately half the gap.
        // If the book is very low, the sculpted pedestal becomes a thin inlay.
        float height = Mathf.Clamp(gap * .48f, .035f, .50f);
        float rootY = gap < .09f ? Mathf.Min(floor, lowest - height - .025f) : floor;
        fit.ground = new Vector3(pivot.x, rootY, pivot.z);
        fit.radius = Mathf.Max(.75f, sweep + .20f);
        fit.height = height;
        fit.veilHeight = Mathf.Clamp((highest - floor) * .50f, .55f, 1.8f);
        return true;
    }

    private static GameObject GetOrBuildPrefab()
    {
        GameObject found = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (found) return found; // Preserve user-edited materials, mesh and prefab.
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        Shader glow = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Resources/JourneyQuranShrineGlow.shader");
        if (!lit || !glow)
        {
            Debug.LogError("Quran Shrines: missing URP/Lit or Journey/Quran Shrine Glow shader.");
            return null;
        }
        EnsureFolder("Assets/Game", "QuranShrines");
        EnsureFolder(Folder, "Generated");

        // Rich jewel-toned stone, polished edge and warm brass with modest
        // emission. Real directional-light shadows shade the faceted bevels.
        Material basalt = Lit(lit, "01 Obsidian Stone", new Color(.045f,.085f,.085f), .10f, .25f, Color.black);
        Material jade = Lit(lit, "02 Deep Turquoise", new Color(.035f,.32f,.29f), .18f, .60f, new Color(.006f,.035f,.030f));
        Material brass = Lit(lit, "03 Brushed Gold", new Color(.82f,.49f,.115f), .65f, .63f, new Color(.12f,.050f,.006f));
        Material inlay = Lit(lit, "04 Pale Gold Inlay", new Color(.95f,.69f,.27f), .45f, .5f, new Color(.21f,.095f,.012f));

        Material floorGlow = Glow(glow, "05 Ground Aureole", new Color(1f,.51f,.13f,1f), .50f, .80f, 0, 0, 0);
        Material warm = Glow(glow, "06 Gold Halo", new Color(1.35f,.66f,.13f,1f), 1.3f, .9f, 1, .65f, 1.0f);
        Material teal = Glow(glow, "07 Turquoise Halo", new Color(.09f,1.0f,.74f,1f), 1.0f, .70f, 1, .8f, -.8f);
        Material veil = Glow(glow, "08 Veil of Light", new Color(1f,.75f,.35f,1f), .22f, .35f, 2, 0f,.65f);
        Material motes = Glow(glow, "09 Floating Light Motes", new Color(1.3f,.82f,.28f,1f), 1.1f, 1f, 0, 0, 0);

        Mesh body = SaveMesh("Octagonal carved body", BuildBody());
        Mesh disc = SaveMesh("Soft glow disc", BuildDisc());
        Mesh ringA = SaveMesh("Broken outer gold circle", BuildRing(.89f, 1.12f, 8, .81f));
        Mesh ringB = SaveMesh("Inner turquoise circle", BuildRing(.68f, .86f, 4, .88f));
        Mesh column = SaveMesh("Feathered rising veil", BuildVeil());

        var root = new GameObject("Quran Shrine");
        try
        {
            var art = root.AddComponent<JourneyQuranShrine>();
            GameObject stone = MeshObject("Layered octagonal plinth", root.transform, body,
                new[] { basalt, jade, brass, inlay }, true);
            stone.transform.localScale = new Vector3(1f, .35f, 1f);
            art.stoneRoot = stone.transform;
            var fx = new GameObject("Light and floating motes");
            fx.transform.SetParent(root.transform, false);
            fx.transform.localPosition = Vector3.up * .365f;
            art.effectsRoot = fx.transform;

            var f = MeshObject("Ground light pool", fx.transform, disc, new[] { floorGlow }, false);
            f.transform.localScale = new Vector3(1.3f, 1f, 1.3f);
            f.transform.localPosition = Vector3.up * -.338f;
            art.groundGlow = f.transform;

            var outer = MeshObject("Gold orbit - 8 segments", fx.transform, ringA, new[] { warm }, false);
            outer.transform.localPosition = Vector3.up * .035f;
            art.outerHalo = outer.transform;
            var inner = MeshObject("Turquoise orbit - 4 segments", fx.transform, ringB, new[] { teal }, false);
            inner.transform.localPosition = Vector3.up * .12f;
            art.innerHalo = inner.transform;
            var light = MeshObject("Delicate rising light", fx.transform, column, new[] { veil }, false);
            light.transform.localScale = new Vector3(1f, 1.1f, 1f);
            art.lightVeil = light.transform;
            art.sparks = BuildMotes(fx.transform, motes);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("Quran Shrines: reusable prefab generated at " + PrefabPath);
            return saved;
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
    }

    private static Material Lit(Shader shader, string name, Color color, float metallic, float smooth, Color emission)
    {
        string path = Art + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing) return existing;
        var mat = new Material(shader) { name = name, enableInstancing = true };
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f)
        {
            mat.SetColor("_EmissionColor", emission);
            mat.EnableKeyword("_EMISSION");
        }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static Material Glow(Shader shader, string name, Color color, float intensity, float opacity,
        float mode, float flow, float speed)
    {
        string path = Art + "/" + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing) return existing;
        var mat = new Material(shader) { name = name };
        mat.SetColor("_Color", color);
        mat.SetFloat("_Intensity", intensity);
        mat.SetFloat("_Opacity", opacity);
        mat.SetFloat("_Mode", mode);
        mat.SetFloat("_Flow", flow);
        mat.SetFloat("_Speed", speed);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static Mesh SaveMesh(string name, Mesh mesh)
    {
        string path = Art + "/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing) { UnityEngine.Object.DestroyImmediate(mesh); return existing; }
        mesh.name = name;
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material[] materials, bool shadow)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.receiveShadows = shadow;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        if (!shadow)
        {
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        return go;
    }

    private static ParticleSystem BuildMotes(Transform parent, Material material)
    {
        var go = new GameObject("Drifting gold motes", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, .04f, 0f);
        var ps = go.GetComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.duration = 4f; main.playOnAwake = true; main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.7f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(.035f, .085f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.025f,.07f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f,.72f,.3f), new Color(.52f,1f,.84f));
        main.maxParticles = 18; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var emission = ps.emission; emission.enabled = true; emission.rateOverTime = 5f;
        var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = .91f; shape.radiusThickness = .28f; shape.rotation = new Vector3(90f,0f,0f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(-.055f,.055f);
        vel.y = new ParticleSystem.MinMaxCurve(.18f,.43f);
        vel.z = new ParticleSystem.MinMaxCurve(-.055f,.055f);
        var color = ps.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0f), new GradientColorKey(Color.white,1f) },
            new[] { new GradientAlphaKey(0f,0f), new GradientAlphaKey(.85f,.20f),
                new GradientAlphaKey(.55f,.68f), new GradientAlphaKey(0f,1f) });
        color.color = new ParticleSystem.MinMaxGradient(gradient);
        var render = go.GetComponent<ParticleSystemRenderer>();
        render.renderMode = ParticleSystemRenderMode.Billboard;
        render.sharedMaterial = material;
        render.shadowCastingMode = ShadowCastingMode.Off;
        render.receiveShadows = false;
        return ps;
    }

    // Mesh builder groups all hard-edged ornaments into four submeshes, so a
    // whole pedestal uses only four solid draw calls, not dozens of objects.
    private sealed class Builder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<int>[] triangles;
        public Builder(int slots) { triangles = Enumerable.Range(0, slots).Select(_ => new List<int>()).ToArray(); }
        private int Add(Vector3 p, Vector2 uv)
        { int id = vertices.Count; vertices.Add(p); uvs.Add(uv); colors.Add(new Color32(255,255,255,255)); return id; }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, int slot)
        {
            triangles[slot].Add(Add(a, Vector2.zero));
            triangles[slot].Add(Add(b, Vector2.right));
            triangles[slot].Add(Add(c, Vector2.up));
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int slot,
            Vector2 ua = default, Vector2 ub = default, Vector2 uc = default, Vector2 ud = default)
        {
            int i = Add(a, ua); Add(b, ub); Add(c, uc); Add(d, ud);
            triangles[slot].AddRange(new[] { i, i+1, i+2, i, i+2, i+3 });
        }
        public Mesh Finish()
        {
            var mesh = new Mesh();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetColors(colors);
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; ++i) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static Vector3 Polar(float r, float y, float a) =>
        new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
    private static float OctAngle(int i) => Mathf.PI * .125f + i * Mathf.PI * .25f;

    private static Mesh BuildBody()
    {
        // Radii and normalized heights; rescaled independently for each book.
        float[] radii = {.90f,1f,1f,.96f,.84f,.80f,.80f,.88f,.96f,.96f,.91f};
        float[] heights = {-.12f,-.02f,.10f,.18f,.23f,.30f,.69f,.74f,.83f,.91f,1f};
        int[] mat = {0,0,2,0,2,1,2,0,2,2};
        var b = new Builder(4);
        for (int slice = 0; slice < radii.Length - 1; slice++)
            for (int i = 0; i < 8; i++)
                b.Quad(Polar(radii[slice], heights[slice], OctAngle(i)),
                    Polar(radii[slice+1], heights[slice+1], OctAngle(i)),
                    Polar(radii[slice+1], heights[slice+1], OctAngle(i+1)),
                    Polar(radii[slice], heights[slice], OctAngle(i+1)), mat[slice]);

        for (int i = 0; i < 8; i++)
            b.Tri(new Vector3(0f, 1f, 0f), Polar(.91f, 1f, OctAngle(i+1)), Polar(.91f, 1f, OctAngle(i)), 1);

        // Geometric brass inlays on the eight recessed side panels.
        for (int i = 0; i < 8; i++)
        {
            float a = OctAngle(i) + Mathf.PI * .125f;
            Vector3 n = Polar(1, 0, a);
            Vector3 tangent = new Vector3(-n.z,0f,n.x);
            Vector3 middle = n * (.80f * Mathf.Cos(Mathf.PI*.125f) + .004f) + Vector3.up*.49f;
            Vector3 top = middle + Vector3.up*.15f, bottom = middle - Vector3.up*.15f;
            Vector3 left = middle - tangent*.095f, right = middle + tangent*.095f;
            b.Tri(top, right, left, 3); b.Tri(right,bottom,left,3);
            Vector3 raised = middle + n*.005f;
            b.Tri(raised+Vector3.up*.095f, raised+tangent*.055f,raised-tangent*.055f,0);
            b.Tri(raised+tangent*.055f, raised-Vector3.up*.095f,raised-tangent*.055f,0);
        }

        // Two interlocking squares form a restrained eight-point star,
        // framed with octagonal and circular gold engraving. No written
        // script or religious lettering is placed on the floor.
        for (int i = 0; i < 8; i++)
        {
            Ribbon(b, Polar(.83f,1.007f,OctAngle(i)), Polar(.83f,1.007f,OctAngle(i+1)), .012f, 2);
            Ribbon(b, Polar(.76f,1.010f,OctAngle(i)), Polar(.76f,1.010f,OctAngle(i+1)), .009f, 3);
            float a = i*Mathf.PI*.25f;
            Vector3 outer = Polar(.70f,1.013f,a), innerL = Polar(.56f,1.013f,a-.12f),
                innerR = Polar(.56f,1.013f,a+.12f);
            b.Tri(outer,innerL,innerR,3);
            Ribbon(b,Polar(.69f,1.012f,a),Polar(.69f,1.012f,a+Mathf.PI*.5f),.014f,2);
        }
        for (int i = 0; i < 48; i++)
        {
            float a = i * Mathf.PI * 2f / 48f, c = (i+1)*Mathf.PI*2f/48f;
            Ribbon(b, Polar(.38f,1.014f,a), Polar(.38f,1.014f,c), .017f, 3);
            Ribbon(b, Polar(.32f,1.014f,a), Polar(.32f,1.014f,c), .007f, 2);
        }
        return b.Finish();
    }

    private static void Ribbon(Builder b, Vector3 start, Vector3 end, float width, int material)
    {
        Vector3 side = Vector3.Cross(Vector3.up, (end-start).normalized)*width*.5f;
        b.Quad(start-side,end-side,end+side,start+side,material);
    }

    private static Mesh BuildDisc()
    {
        var b = new Builder(1);
        b.Quad(new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1),0,
            new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0));
        return b.Finish();
    }

    private static Mesh BuildRing(float inner, float outer, int arcs, float fraction)
    {
        var b = new Builder(1);
        for (int arc = 0; arc < arcs; arc++)
            for (int s = 0; s < 16; s++)
            {
                float t0 = (arc + fraction * s/16f)/arcs;
                float t1 = (arc + fraction * (s+1)/16f)/arcs;
                float a = t0*Mathf.PI*2f, c = t1*Mathf.PI*2f;
                b.Quad(Polar(inner,0,a),Polar(inner,0,c),Polar(outer,0,c),Polar(outer,0,a),0,
                    new Vector2(t0,0),new Vector2(t1,0),new Vector2(t1,1),new Vector2(t0,1));
            }
        return b.Finish();
    }

    private static Mesh BuildVeil()
    {
        var b = new Builder(1);
        for (int i = 0; i < 48; i++)
        {
            float t0 = i/48f, t1 = (i+1)/48f;
            float a = t0*Mathf.PI*2f, c = t1*Mathf.PI*2f;
            // Slight taper. The shader feathers the veil to transparent at top/bottom.
            b.Quad(Polar(.90f,0,a),Polar(.60f,1,a),Polar(.60f,1,c),Polar(.90f,0,c),0,
                new Vector2(t0,0),new Vector2(t0,1),new Vector2(t1,1),new Vector2(t1,0));
        }
        return b.Finish();
    }
}
