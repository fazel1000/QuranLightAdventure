#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(JourneyApiary))]
public sealed class JourneyApiaryEditor : Editor
{
    static Terrain Nearest(Scene scene,Vector3 center)
    {
        Terrain best=null;float dist=float.MaxValue;
        foreach(var t in Terrain.activeTerrains)
        {
            if(!t.terrainData || t.gameObject.scene!=scene)continue;
            var b=t.terrainData.bounds;b.center+=t.transform.position;
            float d=b.SqrDistance(center);
            if(d<dist){dist=d;best=t;}
        }
        return best;
    }
    static Vector3 Ground(Terrain t, Vector3 center)
    {
        if(!t)return center;
        Vector3 o=t.transform.position;
        Vector3 size=t.terrainData.size;
        center.x=Mathf.Clamp(center.x,o.x,o.x+size.x);
        center.z=Mathf.Clamp(center.z,o.z,o.z+size.z);
        center.y=o.y+t.SampleHeight(center);
        return center;
    }
    [MenuItem("Quran Kids/Bees/Setup First Grade Hive")]
    static void Install()
    {
        Scene scene=SceneManager.GetActiveScene();
        if(Application.isPlaying || scene.name!="First Grade of Elementary School")
        {Debug.LogWarning("Open First Grade of Elementary School outside Play Mode.");return;}
        foreach(var root in scene.GetRootGameObjects())
        {
            var existing=root.GetComponentInChildren<JourneyApiary>(true);
            if(existing){Selection.activeGameObject=existing.gameObject;return;}
        }
        var go=new GameObject("Journey Apiary");
        Undo.RegisterCreatedObjectUndo(go,"Create apiary");
        var hive=Undo.AddComponent<JourneyApiary>(go);
        Vector3 p=SceneView.lastActiveSceneView?SceneView.lastActiveSceneView.pivot:Vector3.zero;
        hive.flowerTerrain=Nearest(scene,p);
        hive.hivePosition=Ground(hive.flowerTerrain,p);
        Selection.activeGameObject=go;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Set Hive Position and check the flower layers in the Inspector. Save the scene.",go);
    }
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var h=(JourneyApiary)target;
        DrawPropertiesExcluding(serializedObject,"m_Script","flowerLayers");
        serializedObject.ApplyModifiedProperties();
        EditorGUILayout.Space();
        if(Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Flower targets and colony size are sampled once. Edit these before Play.",MessageType.Info);
            return;
        }
        if(GUILayout.Button("Place honey jar 3 m from hive and enable manual XYZ"))
        {
            Undo.RecordObject(h,"Place honey jar");
            h.honeyJarPosition=h.DefaultHoneyPosition();
            h.useCustomHoneyPosition=true;
            EditorUtility.SetDirty(h);PrefabUtility.RecordPrefabInstancePropertyModifications(h);
        }
        if(GUILayout.Button("Snap hive base to terrain"))
        {
            var t=h.flowerTerrain?h.flowerTerrain:Nearest(h.gameObject.scene,h.hivePosition);
            if(t){Undo.RecordObject(h,"Ground hive");h.hivePosition=Ground(t,h.hivePosition);EditorUtility.SetDirty(h);}
        }
        if(GUILayout.Button("Frame hive in Scene view") && SceneView.lastActiveSceneView)
            SceneView.lastActiveSceneView.Frame(new Bounds(h.hivePosition+Vector3.up*h.hiveScale,Vector3.one*4*h.hiveScale),false);
        if(h.flowerTips.Length>0)EditorGUILayout.HelpBox("Assigned Flower Tips take priority over terrain details.",MessageType.Info);
        var terrain=h.flowerTerrain?h.flowerTerrain:Nearest(h.gameObject.scene,h.hivePosition);
        if(!terrain || !terrain.terrainData)return;
        EditorGUILayout.LabelField("Flower Layers | "+terrain.name,EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Check only flowers. Empty selection uses names marked (auto). For separate flower objects assign their blossom transforms to Flower Tips.",MessageType.Info);
        var list=new List<int>(h.flowerLayers);
        bool changed=false;
        var layers=terrain.terrainData.detailPrototypes;
        for(int i=0;i<layers.Length;i++)
        {
            var d=layers[i];
            string id=JourneyApiary.LayerName(d);
            Object sample=d.prototype?(Object)d.prototype:d.prototypeTexture;
            var label=new GUIContent(i+"  "+id+(JourneyApiary.NamedFlower(id)?" (auto)":""),
                sample?AssetPreview.GetMiniThumbnail(sample):null);
            bool was=list.Contains(i);
            bool now=EditorGUILayout.ToggleLeft(label,was,GUILayout.Height(24));
            if(was==now)continue;
            changed=true;
            if(now)list.Add(i);else list.Remove(i);
        }
        if(GUILayout.Button("Reset layer selection to automatic")){list.Clear();changed=true;}
        if(changed)
        {
            Undo.RecordObject(h,"Select flowers");
            h.flowerLayers=list.ToArray();EditorUtility.SetDirty(h);
            PrefabUtility.RecordPrefabInstancePropertyModifications(h);
        }
    }
    void OnSceneGUI()
    {
        var h=(JourneyApiary)target;
        var p=h.hivePosition;var rot=Quaternion.Euler(0,h.hiveYaw,0);
        Handles.color=new Color(1,.66f,.12f);
        Handles.DrawWireDisc(p,Vector3.up,h.hiveScale);
        Handles.DrawWireDisc(p+Vector3.up*h.hiveScale,Vector3.up,.88f*h.hiveScale);
        Handles.DrawWireDisc(p+Vector3.up*h.hiveScale*1.87f,Vector3.up,.36f*h.hiveScale);
        Vector3 entry=p+(Vector3.up*.83f+rot*Vector3.forward*1.07f)*h.hiveScale;
        Handles.DrawWireDisc(entry,rot*Vector3.forward,.3f*h.hiveScale);
        Handles.ArrowHandleCap(0,entry,rot,h.hiveScale,EventType.Repaint);
        Handles.Label(p+Vector3.up*h.hiveScale*2.4f,"Hive entrance | "+p.ToString("F2"));
        Handles.color=new Color(.46f,1,.54f,.7f);
        Handles.DrawWireDisc(p,Vector3.up,h.SearchRadius);
        if(Application.isPlaying)return;
        Vector3 honey=h.useCustomHoneyPosition?h.honeyJarPosition:h.DefaultHoneyPosition();
        Handles.color=new Color(1,.57f,.04f);
        Handles.DrawWireDisc(honey,Vector3.up,.405f*h.honeyJarScale);
        Handles.DrawWireDisc(honey+Vector3.up*.85f*h.honeyJarScale,Vector3.up,.3f*h.honeyJarScale);
        Handles.Label(honey+Vector3.up*h.honeyJarScale,"Honey jar");
        if(h.useCustomHoneyPosition)
        {
            EditorGUI.BeginChangeCheck();
            Vector3 moved=Handles.PositionHandle(honey,Quaternion.identity);
            if(EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(h,"Move jar");h.honeyJarPosition=moved;
                EditorUtility.SetDirty(h);PrefabUtility.RecordPrefabInstancePropertyModifications(h);
            }
        }
        EditorGUI.BeginChangeCheck();
        Vector3 next=Handles.PositionHandle(p,Quaternion.identity);
        if(EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(h,"Move hive");h.hivePosition=next;
            EditorUtility.SetDirty(h);PrefabUtility.RecordPrefabInstancePropertyModifications(h);
        }
    }
}
#endif
