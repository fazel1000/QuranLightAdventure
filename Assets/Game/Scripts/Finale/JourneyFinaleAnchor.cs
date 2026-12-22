using UnityEngine;
using UnityEngine.SceneManagement;

// The Transform is the exact world-space base of the 8.7m courtyard.
// Move freely; Y rotation is the gate's facing. Scale and X/Z tilt are ignored.
[DisallowMultipleComponent, AddComponentMenu("Quran Kids/Finale Anchor")]
public sealed class JourneyFinaleAnchor : MonoBehaviour
{
    private const float Radius = 4.35f;
    private void OnDrawGizmos()
    {
        var previous=Gizmos.matrix;
        Gizmos.matrix=Matrix4x4.TRS(transform.position,Quaternion.Euler(0,transform.eulerAngles.y,0),Vector3.one);
        Gizmos.color=new Color(1f,.77f,.25f,1f);
        const int steps=64;
        for(int i=0;i<steps;i++)
        {
            float a=i*2*Mathf.PI/steps,b=(i+1)*2*Mathf.PI/steps;
            Gizmos.DrawLine(new Vector3(Mathf.Cos(a)*Radius,.10f,Mathf.Sin(a)*Radius),new Vector3(Mathf.Cos(b)*Radius,.10f,Mathf.Sin(b)*Radius));
            // Front outline of the actual portal in Scene view.
            Gizmos.DrawLine(new Vector3(Mathf.Cos(a)*3.3f,3.45f+Mathf.Sin(a)*3.3f,0),new Vector3(Mathf.Cos(b)*3.3f,3.45f+Mathf.Sin(b)*3.3f,0));
        }
        Gizmos.color=new Color(.2f,.9f,1f,1f);
        Gizmos.DrawLine(Vector3.zero,Vector3.forward*3f);
        Gizmos.DrawLine(Vector3.forward*3f,new Vector3(.35f,0,2.4f));
        Gizmos.DrawLine(Vector3.forward*3f,new Vector3(-.35f,0,2.4f));
        Gizmos.matrix=previous;
    }
#if UNITY_EDITOR
    [UnityEditor.MenuItem("Quran Kids/Finale/Create or Select Portal Anchor")]
    private static void CreateOrSelect()
    {
        if(UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("Stop Play Mode before creating the portal anchor.");return;}
        var scene=SceneManager.GetActiveScene();
        if(scene.name!=JourneyFirstGradeFinale.SceneName){Debug.LogWarning("Open First Grade of Elementary School first.");return;}
        foreach(var root in scene.GetRootGameObjects())
        {
            var existing=root.GetComponentInChildren<JourneyFinaleAnchor>(true);
            if(existing){UnityEditor.Selection.activeGameObject=existing.gameObject;return;}
            if(root.name=="Journey Finale Anchor")
            {
                UnityEditor.Undo.AddComponent<JourneyFinaleAnchor>(root);UnityEditor.Selection.activeGameObject=root;
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);return;
            }
        }
        var go=new GameObject("Journey Finale Anchor");UnityEditor.Undo.RegisterCreatedObjectUndo(go,"Create Finale Anchor");
        Vector3 destination=Vector3.zero;
        var view=UnityEditor.SceneView.lastActiveSceneView;
        if(view) destination=view.pivot;
        else foreach(var root in scene.GetRootGameObjects())
        {
            var guide=root.GetComponentInChildren<JourneyMinimapQuestGuide>(true);
            if(guide&&guide.naas!=null&&guide.naas.board){destination=guide.naas.board.transform.position+Vector3.right*12f;break;}
        }
        go.transform.position=destination;
        UnityEditor.Undo.AddComponent<JourneyFinaleAnchor>(go);
        Snap(go.transform);
        UnityEditor.Selection.activeGameObject=go;UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Finale anchor created. Move/rotate or enter Transform Position values, then save the scene.",go);
    }
    [UnityEditor.MenuItem("Quran Kids/Finale/Snap Selected Anchor to Ground")]
    private static void SnapSelection()
    {
        if(UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)return;
        var selected=UnityEditor.Selection.activeGameObject;
        if(!selected||!selected.TryGetComponent<JourneyFinaleAnchor>(out _)){Debug.LogWarning("Select Journey Finale Anchor first.");return;}
        UnityEditor.Undo.RecordObject(selected.transform,"Snap Finale Anchor");Snap(selected.transform);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(selected.scene);
    }
    private static void Snap(Transform target)
    {
        Vector3 p=target.position;float closest=float.MaxValue;bool found=false;Vector3 ground=p;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*100f,Vector3.down,300f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if(!hit.collider||hit.collider.gameObject.scene!=target.gameObject.scene||hit.normal.y<.65f)continue;
            float distance=Mathf.Abs(hit.point.y-p.y);if(distance>=closest)continue;
            closest=distance;ground=hit.point;found=true;
        }
        if(found)target.position=new Vector3(p.x,ground.y,p.z);
        else Debug.LogWarning("Finale anchor: no ground found at this X/Z. Set Y manually.",target);
    }
#endif
}
