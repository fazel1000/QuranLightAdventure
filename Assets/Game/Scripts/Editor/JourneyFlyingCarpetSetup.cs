#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Cameras;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static class JourneyFlyingCarpetSetup
{
    private const string SceneName="First Grade of Elementary School";
    private const string Folder="Assets/Game/FlyingCarpet/";
    private const string Generated=Folder+"Generated/";
    private const string RideName="Journey Flying Carpet Ride";
    private const float Grid=8f;

    [MenuItem("Quran Kids/Flying Carpet/Build and Place Carpet")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene=SceneManager.GetActiveScene();
        if (scene.name!=SceneName) { Debug.LogError("Open "+SceneName+" first."); return; }
        var player=All<Character>(scene).FirstOrDefault(c=>c.IsPlayer);
        var menu=All<JourneyMenuController>(scene).FirstOrDefault();
        var pilot=All<JourneyAirWaterPilot>(scene).FirstOrDefault();
        var water=All<JourneyWaterVolume>(scene).FirstOrDefault(v=>v.IsUsable);
        var terrain=All<Terrain>(scene).Where(t=>t.terrainData && t.isActiveAndEnabled).ToArray();
        var labelSource=All<JourneyChestPanel>(scene).Select(c=>c.titleText).FirstOrDefault(t=>t);
        if (!labelSource) labelSource=All<TMP_Text>(scene).FirstOrDefault(t=>t is RTLTMPro.RTLTextMeshPro);
        Camera camera=pilot && pilot.viewCamera?pilot.viewCamera:Camera.main;
        TCamera gc=pilot && pilot.gameCreatorCamera?pilot.gameCreatorCamera:All<TCamera>(scene).FirstOrDefault();
        if (!player || !menu || !camera || !gc || !water || terrain.Length==0 || !labelSource)
        { Debug.LogError("Missing Player, camera, water/terrain or localized label. Open the configured gameplay scene."); return; }
        var rugTex=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"Art/CarpetWeave.png");
        var buttonSprite=AssetDatabase.LoadAssetAtPath<Sprite>(Folder+"Art/BoardButton.png");
        var icon=AssetDatabase.LoadAssetAtPath<Sprite>(Folder+"Art/CarpetIcon.png");
        var bar=AssetDatabase.LoadAssetAtPath<Sprite>(Folder+"Art/FlightProgress.png");
        var clothShader=Shader.Find("Journey/Flying Carpet Cloth");
        var glowShader=Shader.Find("Journey/Quran Shrine Glow");
        var wind=AssetDatabase.LoadAssetAtPath<AudioClip>(Folder+"Audio/SoftFlightWind.ogg");
        var takeoff=AssetDatabase.LoadAssetAtPath<AudioClip>(Folder+"Audio/CarpetTakeoff.ogg");
        var landing=AssetDatabase.LoadAssetAtPath<AudioClip>(Folder+"Audio/CarpetLanding.ogg");
        if (!rugTex || !buttonSprite || !icon || !bar || !clothShader || !glowShader || !wind || !takeoff || !landing)
        { Debug.LogError("Wait for the flying carpet art, shaders and audio to import, then retry."); return; }
        if (!AssetDatabase.IsValidFolder(Generated.TrimEnd('/'))) AssetDatabase.CreateFolder(Folder.TrimEnd('/'),"Generated");
        var cloth=MaterialAsset("Woven Cloth",clothShader);
        cloth.SetTexture("_BaseMap",rugTex); cloth.SetFloat("_Wave",.13f); cloth.SetFloat("_WindSpeed",1.7f);
        var gold=MaterialAsset("Soft Golden Aura",glowShader);
        gold.SetColor("_Color",new Color(1f,.65f,.20f,1f));gold.SetFloat("_Intensity",.45f);gold.SetFloat("_Opacity",.65f);
        var sparks=MaterialAsset("Airborne Gold Motes",glowShader);
        sparks.SetColor("_Color",new Color(1f,.78f,.40f,1f));sparks.SetFloat("_Intensity",1.5f);sparks.SetFloat("_Opacity",.9f);
        EditorUtility.SetDirty(cloth); EditorUtility.SetDirty(gold); EditorUtility.SetDirty(sparks);
        Mesh rugMesh=AssetDatabase.LoadAssetAtPath<Mesh>(Generated+"Flying Carpet Mesh.asset");
        if (!rugMesh) { rugMesh=BuildMesh(); AssetDatabase.CreateAsset(rugMesh,Generated+"Flying Carpet Mesh.asset"); }

        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build automatic flying carpet");
        var ride=All<JourneyFlyingCarpet>(scene).FirstOrDefault();
        bool fresh=!ride;
        if (!ride)
        {
            var go=new GameObject(RideName);
            SceneManager.MoveGameObjectToScene(go,scene);Undo.RegisterCreatedObjectUndo(go,"Create carpet attraction");
            ride=Undo.AddComponent<JourneyFlyingCarpet>(go);
        }
        Undo.RecordObject(ride,"Connect flying carpet system");
        ride.player=player;ride.menu=menu;ride.viewCamera=camera;ride.gameCreatorCamera=gc;ride.waterVolume=water;
        ride.suspendWhileRiding=pilot&&pilot.suspendWhileRiding!=null?pilot.suspendWhileRiding:Array.Empty<Behaviour>();
        ride.onFootUI=pilot&&pilot.onFootUI!=null?pilot.onFootUI:Array.Empty<GameObject>();
        ride.dock=Child(ride.transform,"Carpet Dock");
        ride.islandCentre=Child(ride.transform,"Island Centre");
        ride.boardingPoint=Child(ride.transform,"Boarding Point");
        ride.carpetBody=Child(ride.transform,"Flying Carpet Body");
        if (fresh)
        {
            Vector3 shoreAnchor=player.transform.position;
            var heli=All<JourneyAirWaterVehicle>(scene).FirstOrDefault(v=>v.kind==JourneyAirWaterVehicle.VehicleKind.Helicopter);
            if (heli) shoreAnchor=heli.exitPoint?heli.exitPoint.position:heli.transform.position;
            bool island=FindIsland(terrain,water,shoreAnchor,out Vector3 centre,out float radius);
            ride.islandCentre.position=centre;ride.islandRadius=radius;
            Physics.SyncTransforms();
            bool dock=FindDock(terrain,water,shoreAnchor,centre,radius,out Vector3 place,out Vector3 board);
            if (!dock) dock=FindDock(terrain,water,player.transform.position,centre,radius,out place,out board);
            ride.dock.position=place;ride.boardingPoint.position=board;
            FaceDock(ride);
            ride.routeReady=island&&dock;
            if (!island) Debug.LogWarning("Island could not be isolated in the terrain grid. Move Island Centre onto your island, set Island Radius to surround it, then run Confirm Route Markers.");
            if (!dock) Debug.LogWarning("No clear dry dock found. Move Carpet Dock and Boarding Point onto dry, level terrain and run Confirm Route Markers.");
        }
        ride.carpetBody.SetPositionAndRotation(ride.dock.position+Vector3.up*ride.hoverHeight,ride.dock.rotation);
        AssignParkingCollider(ride);
        ride.clothVisual=Child(ride.carpetBody,"Wind-woven carpet");
        var mf=GetOrAdd<MeshFilter>(ride.clothVisual.gameObject);mf.sharedMesh=rugMesh;
        var mr=GetOrAdd<MeshRenderer>(ride.clothVisual.gameObject);mr.sharedMaterial=cloth;
        mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
        // A flat golden aura under the rug and bounded soft particles. No extra
        // real-time lights or particle collisions on Android.
        Transform halo=ride.carpetBody.Find("Under-carpet glow");
        if (!halo)
        {
            var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);quad.name="Under-carpet glow";
            Undo.RegisterCreatedObjectUndo(quad,"Create soft carpet aura");quad.transform.SetParent(ride.carpetBody,false);
            Undo.DestroyObjectImmediate(quad.GetComponent<Collider>());halo=quad.transform;
        }
        halo.localPosition=new Vector3(0,-.22f,0);halo.localRotation=Quaternion.Euler(90f,0,0);halo.localScale=new Vector3(3.9f,5.6f,1f);
        var glow=halo.GetComponent<MeshRenderer>();glow.sharedMaterial=gold;glow.shadowCastingMode=ShadowCastingMode.Off;glow.receiveShadows=false;
        ride.aura=halo.gameObject;ride.aura.SetActive(false);
        ride.motes=Particles(ride.carpetBody,"Golden drifting motes",sparks,false);
        ride.flightTrail=Particles(ride.carpetBody,"Flight sparkle trail",sparks,true);
        ride.windSource=Audio(Child(ride.carpetBody,"Soft wind audio"),true);
        ride.cueSource=Audio(Child(ride.carpetBody,"Takeoff and landing audio"),false);
        ride.windLoop=wind;ride.takeoffSound=takeoff;ride.landingSound=landing;

        SetupUI(ride,buttonSprite,icon,bar,labelSource);
        var marker=GetOrAdd<JourneyMinimapMarker>(ride.dock.gameObject);
        marker.icon=icon;marker.tint=Color.white;marker.size=20f;marker.trackedTarget=ride.dock;marker.keepOnEdge=true;
        EditorUtility.SetDirty(marker);
        EditorUtility.SetDirty(ride);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject=ride.gameObject;
        Debug.Log($"Flying carpet created at {ride.dock.position:F1}; island centre {ride.islandCentre.position:F1}, orbit radius {ride.islandRadius:F1} m. Route ready: {ride.routeReady}. Save scene.",ride);
    }

    [MenuItem("Quran Kids/Flying Carpet/Apply Parking Collider")]
    public static void ApplyParkingCollider()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        var ride = All<JourneyFlyingCarpet>(scene).FirstOrDefault();
        if (!ride || !ride.carpetBody) { Debug.LogError("Existing flying carpet not found."); return; }
        Undo.RecordObject(ride,"Set five metre boarding distance");
        AssignParkingCollider(ride);
        ride.boardingDistance = 5f;
        EditorUtility.SetDirty(ride);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = ride.carpetBody.gameObject;
        Debug.Log("Solid parking collider applied. It switches off during flight. Save scene.", ride);
    }

    private static void AssignParkingCollider(JourneyFlyingCarpet ride)
    {
        Undo.RecordObject(ride,"Assign carpet collider");
        ride.parkingCollider = GetOrAdd<BoxCollider>(ride.carpetBody.gameObject);
        Undo.RecordObject(ride.parkingCollider,"Configure carpet collider");
        ride.ConfigureParkingCollider();
        EditorUtility.SetDirty(ride.parkingCollider);
    }

    [MenuItem("Quran Kids/Flying Carpet/Confirm Route Markers")]
    public static void Confirm()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene=SceneManager.GetActiveScene();var ride=All<JourneyFlyingCarpet>(scene).FirstOrDefault();
        if (!ride || !ride.dock || !ride.boardingPoint || !ride.islandCentre || !ride.waterVolume) return;
        var terrains=All<Terrain>(scene).Where(t=>t.terrainData&&t.isActiveAndEnabled).ToArray();
        if (!Ground(terrains,ride.dock.position,out float dockY,out float dockSlope) ||
            !Ground(terrains,ride.boardingPoint.position,out float boardY,out float boardSlope) ||
            dockSlope>22f || boardSlope>22f ||
            (ride.waterVolume.ContainsHorizontal(ride.dock.position)&&dockY<ride.waterVolume.SurfaceY+.04f) ||
            (ride.waterVolume.ContainsHorizontal(ride.boardingPoint.position)&&boardY<ride.waterVolume.SurfaceY+.04f) ||
            Vector3.Distance(Flat(ride.dock.position),Flat(ride.islandCentre.position))<ride.islandRadius+15f)
        { Debug.LogError("Dock and Boarding Point need dry, level terrain outside the island orbit.");return; }
        Undo.RecordObjects(new Object[]{ride,ride.dock,ride.boardingPoint,ride.carpetBody},"Confirm carpet route");
        Vector3 p=ride.dock.position;p.y=dockY+.04f;ride.dock.position=p;
        p=ride.boardingPoint.position;p.y=boardY+.05f;ride.boardingPoint.position=p;
        FaceDock(ride);
        ride.carpetBody.SetPositionAndRotation(ride.dock.position+Vector3.up*ride.hoverHeight,ride.dock.rotation);
        ride.routeReady=true;EditorUtility.SetDirty(ride);EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Carpet markers confirmed. Runtime will verify the flight height profile and dry exit before boarding. Save the scene.",ride);
    }

    private sealed class Island
    {
        public readonly List<int> cells=new List<int>();
        public bool edge;
        public Vector3 centre;
        public float radius;
    }

    // Sample the local Unity heightmap, not the absent binary TerrainData on
    // GitHub. Connected dry components enclosed by water identify the island.
    private static bool FindIsland(Terrain[] terrains,JourneyWaterVolume water,Vector3 shore,out Vector3 centre,out float radius)
    {
        Bounds bounds=water.Region.bounds;
        centre=bounds.center;centre.y=water.SurfaceY+1f;radius=48f;
        int nx=Mathf.Clamp(Mathf.CeilToInt(bounds.size.x/Grid),8,220), nz=Mathf.Clamp(Mathf.CeilToInt(bounds.size.z/Grid),8,220);
        float dx=bounds.size.x/nx,dz=bounds.size.z/nz;
        bool[] land=new bool[nx*nz], visited=new bool[nx*nz];
        Vector3 Pos(int i)=>new Vector3(bounds.min.x+(i%nx+.5f)*dx,water.SurfaceY,bounds.min.z+(i/nx+.5f)*dz);
        for (int i=0;i<land.Length;i++)
            land[i]=Ground(terrains,Pos(i),out float h,out _) && h>water.SurfaceY+.12f;
        var islands=new List<Island>();
        var queue=new Queue<int>();
        for (int i=0;i<land.Length;i++)
        {
            if (!land[i] || visited[i]) continue;
            var component=new Island();queue.Enqueue(i);visited[i]=true;Vector3 sum=Vector3.zero;
            while (queue.Count>0)
            {
                int j=queue.Dequeue(),x=j%nx,z=j/nx;
                component.cells.Add(j);sum+=Pos(j);
                if (x==0||z==0||x==nx-1||z==nz-1) component.edge=true;
                foreach (int next in new[]{x>0?j-1:-1,x<nx-1?j+1:-1,z>0?j-nx:-1,z<nz-1?j+nx:-1})
                    if (next>=0 && land[next] && !visited[next]) { visited[next]=true;queue.Enqueue(next); }
            }
            if (component.cells.Count<5) continue;
            component.centre=sum/component.cells.Count;
            float max=0f;
            foreach (int j in component.cells) max=Mathf.Max(max,Vector3.Distance(Flat(Pos(j)),Flat(component.centre)));
            component.radius=max+Mathf.Max(dx,dz)*.8f+12f;
            if (component.radius<215f && Vector3.Distance(Flat(component.centre),Flat(shore))>component.radius+30f)
                islands.Add(component);
        }
        var best=islands.Where(c=>!c.edge).OrderByDescending(c=>c.cells.Count).FirstOrDefault();
        if (best==null) return false;
        centre=best.centre;
        if (Ground(terrains,centre,out float ground,out _)) centre.y=ground;
        radius=Mathf.Max(25f,best.radius);
        return true;
    }

    private static bool FindDock(Terrain[] terrains,JourneyWaterVolume water,Vector3 anchor,Vector3 centre,float orbit,out Vector3 dock,out Vector3 board)
    {
        dock=anchor;board=anchor+Vector3.forward*3f;
        float best=float.PositiveInfinity;
        for (float ring=9f;ring<=76f;ring+=5f)
        {
            for (int i=0;i<28;i++)
            {
                Vector3 p=anchor+Quaternion.Euler(0,i*360f/28,0)*Vector3.forward*ring;
                if (!Ground(terrains,p,out float h,out float slope) || slope>13f) continue;
                p.y=h+.05f;
                if (water.ContainsHorizontal(p) && h<water.SurfaceY+.10f) continue;
                Vector3 heading=Flat(centre-p);
                if (heading.magnitude<orbit+18f) continue;
                Quaternion rot=Quaternion.LookRotation(heading.normalized);
                if (Physics.CheckBox(p+Vector3.up*1.2f,new Vector3(1.9f,1f,2.8f),rot,~0,QueryTriggerInteraction.Ignore)) continue;
                foreach (Vector3 offset in new[]{Vector3.back*3.6f,Vector3.right*3.3f,Vector3.left*3.3f,Vector3.forward*3.6f})
                {
                    Vector3 q=p+rot*offset;
                    if (!Ground(terrains,q,out float y,out float qs) || qs>20f || (water.ContainsHorizontal(q)&&y<water.SurfaceY+.10f)) continue;
                    q.y=y+.06f;
                    if (Physics.CheckCapsule(q+Vector3.up*.6f,q+Vector3.up*1.65f,.35f,~0,QueryTriggerInteraction.Ignore)) continue;
                    float score=ring+slope*.4f+qs*.25f;
                    if (score<best) { best=score;dock=p;board=q; }
                }
            }
            if (best<float.PositiveInfinity) return true;
        }
        // The fallback is visible as a marker, but cannot run an unconfirmed route.
        if (Ground(terrains,dock,out float fallback,out _)) dock.y=fallback;
        return false;
    }

    private static bool Ground(Terrain[] terrains,Vector3 p,out float h,out float slope)
    {
        h=float.NegativeInfinity;slope=90f;
        foreach (Terrain t in terrains)
        {
            Vector3 o=t.transform.position,size=t.terrainData.size;
            float u=(p.x-o.x)/size.x,v=(p.z-o.z)/size.z;
            if (u<0||u>1||v<0||v>1) continue;
            float y=o.y+t.terrainData.GetInterpolatedHeight(u,v);
            if (y<h) continue;
            h=y;slope=t.terrainData.GetSteepness(u,v);
        }
        return !float.IsNegativeInfinity(h);
    }
    private static Vector3 Flat(Vector3 p) { p.y=0;return p; }
    private static void FaceDock(JourneyFlyingCarpet ride)
    {
        Vector3 heading=Flat(ride.islandCentre.position-ride.dock.position);
        if (heading.sqrMagnitude>.01f) ride.dock.rotation=Quaternion.LookRotation(heading);
    }

    private static Transform Child(Transform parent,string name)
    {
        var t=parent.Find(name);
        if (t) return t;
        var go=new GameObject(name);Undo.RegisterCreatedObjectUndo(go,"Create "+name);
        go.transform.SetParent(parent,false);return go.transform;
    }
    private static T GetOrAdd<T>(GameObject go) where T:Component
    { T c=go.GetComponent<T>();return c?c:Undo.AddComponent<T>(go); }
    private static Material MaterialAsset(string name,Shader shader)
    {
        string path=Generated+name+".mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material) { material=new Material(shader);material.name=name;AssetDatabase.CreateAsset(material,path); }
        return material;
    }

    private static Mesh BuildMesh()
    {
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();var indices=new List<int>();
        const int nx=18,nz=28;
        for (int z=0;z<=nz;z++)
            for (int x=0;x<=nx;x++)
            {
                float u=x/(float)nx,v=z/(float)nz;
                vertices.Add(new Vector3((u-.5f)*3f,0f,(v-.5f)*4.8f));uv.Add(new Vector2(u,v));colors.Add(Color.white);
            }
        for (int z=0;z<nz;z++)for (int x=0;x<nx;x++)
        {
            int a=z*(nx+1)+x,b=a+1,c=a+nx+1,d=c+1;
            indices.Add(a);indices.Add(c);indices.Add(b);indices.Add(b);indices.Add(c);indices.Add(d);
        }
        // The little woven gold tassels share the same mesh and material.
        for (int side=-1;side<=1;side+=2)
            for (int i=0;i<30;i++)
            {
                float x=Mathf.Lerp(-1.43f,1.43f,i/29f);
                float l=.18f+.07f*Mathf.Sin(i*2.17f);
                int a=vertices.Count;float z=side*2.4f;
                vertices.Add(new Vector3(x-.035f,.005f,z));
                vertices.Add(new Vector3(x+.035f,.005f,z));
                vertices.Add(new Vector3(x+.024f,-.045f,z+side*l));
                vertices.Add(new Vector3(x-.020f,-.045f,z+side*l));
                for (int k=0;k<4;k++) { uv.Add(new Vector2(.018f,.51f));colors.Add(new Color(1f,.96f,.82f)); }
                indices.Add(a);indices.Add(a+2);indices.Add(a+1);indices.Add(a);indices.Add(a+3);indices.Add(a+2);
            }
        var mesh=new Mesh{name="Flying Carpet wind grid with tassels"};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();Bounds bounds=mesh.bounds;bounds.Expand(new Vector3(.3f,1f,.3f));mesh.bounds=bounds;
        return mesh;
    }
    private static ParticleSystem Particles(Transform parent,string name,Material material,bool trail)
    {
        Transform t=Child(parent,name);t.localPosition=trail?new Vector3(0,-.12f,-2.4f):new Vector3(0,-.12f,0);
        var ps=GetOrAdd<ParticleSystem>(t.gameObject);var main=ps.main;
        main.playOnAwake=false;main.loop=true;main.duration=4f;
        main.startLifetime=new ParticleSystem.MinMaxCurve(trail?1.0f:1.4f,trail?1.9f:2.6f);
        main.startSpeed=new ParticleSystem.MinMaxCurve(.15f,.5f);
        main.startSize=new ParticleSystem.MinMaxCurve(.065f,.17f);
        main.startColor=new ParticleSystem.MinMaxGradient(new Color(1f,.73f,.32f,.9f),new Color(.38f,.93f,1f,.7f));
        main.maxParticles=trail?42:38;main.simulationSpace=trail?ParticleSystemSimulationSpace.World:ParticleSystemSimulationSpace.Local;
        main.cullingMode=ParticleSystemCullingMode.PauseAndCatchup;
        var em=ps.emission;em.enabled=true;em.rateOverTime=trail?18f:10f;
        var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;
        shape.scale=trail?new Vector3(2.6f,.12f,.16f):new Vector3(3.1f,.25f,4.65f);
        var col=ps.colorOverLifetime;col.enabled=true;
        var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.85f,.15f),new GradientAlphaKey(.55f,.65f),new GradientAlphaKey(0,1)});
        col.color=new ParticleSystem.MinMaxGradient(gradient);
        var rend=ps.GetComponent<ParticleSystemRenderer>();rend.sharedMaterial=material;rend.renderMode=ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode=ShadowCastingMode.Off;rend.receiveShadows=false;ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }
    private static AudioSource Audio(Transform t,bool loop)
    {
        var a=GetOrAdd<AudioSource>(t.gameObject);a.playOnAwake=false;a.loop=loop;a.spatialBlend=.90f;a.minDistance=5f;a.maxDistance=32f;
        a.dopplerLevel=0f;a.rolloffMode=AudioRolloffMode.Logarithmic;return a;
    }

    private static RectTransform Rect(Transform parent,string name,Vector2 min,Vector2 max,Vector2 size,Vector2 position)
    {
        var old=parent.Find(name);if(old) Undo.DestroyObjectImmediate(old.gameObject);
        var go=new GameObject(name,typeof(RectTransform));Undo.RegisterCreatedObjectUndo(go,"Create "+name);go.transform.SetParent(parent,false);
        var rt=(RectTransform)go.transform;rt.anchorMin=min;rt.anchorMax=max;rt.sizeDelta=size;rt.anchoredPosition=position;return rt;
    }
    private static TMP_Text Label(Transform parent,TMP_Text source,string name,Vector2 min,Vector2 max,int fontSize)
    {
        GameObject go=Object.Instantiate(source.gameObject,parent,false);go.name=name;Undo.RegisterCreatedObjectUndo(go,"Create localized label");
        go.SetActive(true);
        var text=go.GetComponent<TMP_Text>();
        var loc=go.GetComponent<JourneyLocalizedText>();if (loc) Undo.DestroyObjectImmediate(loc);
        var style=go.GetComponent<JourneyLanguageTextStyle>();
        if (style)
        {
            if(style.persian!=null)style.persian.fontSize=0;
            if(style.english!=null)style.english.fontSize=0;
            if(style.arabic!=null)style.arabic.fontSize=0;
        }
        RectTransform rt=text.rectTransform;rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=Vector2.zero;rt.offsetMax=Vector2.zero;rt.localScale=Vector3.one;
        if (text.font && text.font.material) text.fontSharedMaterial=text.font.material;
        text.color=new Color(1f,.97f,.86f);text.enableVertexGradient=false;text.overrideColorTags=true;text.enableAutoSizing=true;
        text.fontSize=fontSize;text.fontSizeMin=fontSize*.58f;text.fontSizeMax=fontSize;text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;
        return text;
    }
    private static void SetupUI(JourneyFlyingCarpet ride,Sprite background,Sprite icon,Sprite bar,TMP_Text labelSource)
    {
        Transform old=ride.transform.Find("Carpet Ride UI");if(old) Undo.DestroyObjectImmediate(old.gameObject);
        var go=new GameObject("Carpet Ride UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go,"Create carpet HUD");go.transform.SetParent(ride.transform,false);
        var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=80;
        var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
        var button=Rect(go.transform,"Board carpet",new Vector2(.5f,.16f),new Vector2(.5f,.16f),new Vector2(438,135),Vector2.zero);
        var img=Undo.AddComponent<Image>(button.gameObject);img.sprite=background;img.type=Image.Type.Simple;
        ride.boardButton=Undo.AddComponent<Button>(button.gameObject);ride.boardButton.targetGraphic=img;
        var pic=Rect(button,"Carpet icon",new Vector2(.04f,.15f),new Vector2(.25f,.85f),Vector2.zero,Vector2.zero);
        var picImage=Undo.AddComponent<Image>(pic.gameObject);picImage.sprite=icon;picImage.preserveAspect=true;picImage.raycastTarget=false;
        ride.boardLabel=Label(button,labelSource,"Board label",new Vector2(.26f,.14f),new Vector2(.95f,.88f),52);
        JourneyLocalizedText.Write(ride.boardLabel,JourneyLocalization.Choose("سوار قالیچه شو","Ride the carpet","اركب البساط"));
        button.gameObject.SetActive(false);
        var status=Rect(go.transform,"Flight progress",new Vector2(.5f,.13f),new Vector2(.5f,.13f),new Vector2(480,132),Vector2.zero);
        var si=Undo.AddComponent<Image>(status.gameObject);si.sprite=background;si.raycastTarget=false;
        ride.statusLabel=Label(status,labelSource,"Flight label",new Vector2(.06f,.30f),new Vector2(.94f,.87f),44);
        var track=Rect(status,"Track",new Vector2(.15f,.16f),new Vector2(.85f,.24f),Vector2.zero,Vector2.zero);
        var trackImage=Undo.AddComponent<Image>(track.gameObject);trackImage.color=new Color(.03f,.19f,.23f,.9f);trackImage.raycastTarget=false;
        var fill=Rect(track,"Golden progress",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
        ride.progressFill=Undo.AddComponent<Image>(fill.gameObject);ride.progressFill.sprite=bar;
        ride.progressFill.type=Image.Type.Filled;ride.progressFill.fillMethod=Image.FillMethod.Horizontal;
        ride.progressFill.fillAmount=0;ride.progressFill.color=new Color(1f,.76f,.25f);ride.progressFill.raycastTarget=false;
        ride.statusPanel=status.gameObject;status.gameObject.SetActive(false);
    }
    private static IEnumerable<T> All<T>(Scene scene) where T:Component =>
        scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<T>(true));
}
#endif
