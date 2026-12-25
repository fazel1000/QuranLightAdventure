using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public sealed class JourneySeaPoints : MonoBehaviour
{
    Transform player, head;
    RectTransform panel;
    Camera view;
    CanvasGroup fade;
    float elapsed;
    static float last;
    static int lane;
    // Resolve just once per scene, even with many treasures. Test squared distance
    // each frame for a hard 15 m cutoff, without disabling the pickup or its collider.
    const float AnimationRadius = 15f;
    static Transform cachedPlayer;
    static int lookupFrame = -1;
    static int lookupScene = -1;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        cachedPlayer = null;
        lookupFrame = lookupScene = -1;
        last = -10f;
        lane = 0;
    }
    internal static bool AnimateNearPlayer(Transform gem)
    {
        Scene scene = gem.gameObject.scene;
        if (!cachedPlayer || cachedPlayer.gameObject.scene != scene || !cachedPlayer.gameObject.activeInHierarchy)
        {
            if (lookupScene == scene.handle && Time.frameCount < lookupFrame) return false;
            lookupScene = scene.handle;
            lookupFrame = Time.frameCount + 30;
            cachedPlayer = null;
            foreach (var swimmer in Object.FindObjectsByType<JourneyPlayerSwimming>(FindObjectsSortMode.None))
            {
                if (swimmer.gameObject.scene != scene || !swimmer.player || !swimmer.player.IsPlayer) continue;
                cachedPlayer = swimmer.player.transform;
                lookupFrame = -1;
                break;
            }
        }
        return cachedPlayer && (cachedPlayer.position - gem.position).sqrMagnitude <= AnimationRadius * AnimationRadius;
    }
    public static void Show(Transform player, Camera view, int amount)
    {
        if(!player) return;
        var root=new GameObject("Sea reward",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));
        SceneManager.MoveGameObjectToScene(root,player.gameObject.scene);
        var canvas=root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=29000;
        var points=root.AddComponent<JourneySeaPoints>();
        points.fade=root.GetComponent<CanvasGroup>();
        points.fade.blocksRaycasts=false;
        points.fade.interactable=false;
        points.player=player;points.view=view;
        foreach(var a in player.GetComponentsInChildren<Animator>())
        {
            if(!a.isHuman || !a.avatar || !a.avatar.isValid)continue;
            points.head=a.GetBoneTransform(HumanBodyBones.Head);
            if(points.head)break;
        }
        var go=new GameObject("Points",typeof(RectTransform),typeof(Text),typeof(Outline));
        points.panel=go.GetComponent<RectTransform>();
        points.panel.SetParent(root.transform,false);
        points.panel.anchorMin=points.panel.anchorMax=Vector2.zero;
        points.panel.sizeDelta=new Vector2(380,112);
        var text=go.GetComponent<Text>();
        text.raycastTarget=false;
        text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize=68;text.fontStyle=FontStyle.Bold;
        text.alignment=TextAnchor.MiddleCenter;
        text.text="+"+amount;
        text.color=amount==200?new Color(.33f,1,.94f):new Color(1,.87f,.19f);
        var outline=go.GetComponent<Outline>();
        outline.effectDistance=new Vector2(3,-3);
        outline.effectColor=new Color(.035f,.088f,.18f,.96f);
        lane=Time.unscaledTime-last<.45f?(lane+1)%3:0;
        last=Time.unscaledTime;points.slot=lane;
        points.fade.alpha=0;
    }
    int slot;
    void LateUpdate()
    {
        elapsed+=Time.unscaledDeltaTime;
        float t=elapsed/1.25f;
        if(!player || t>=1){Destroy(gameObject);return;}
        if(!view || !view.isActiveAndEnabled)view=Camera.main;
        if(!view){fade.alpha=0;return;}
        var pos=view.WorldToScreenPoint(head?head.position:player.position+Vector3.up*.94f);
        float k=Mathf.Clamp(Screen.height/1050f,.48f,1.7f);
        if(pos.z<=0){fade.alpha=0;return;}
        float x=slot==0?0:slot==1?-98:98;
        float y=65+100*t+(slot==0?0:49);
        panel.anchoredPosition=new Vector2(Mathf.Clamp(pos.x+x*k,95*k,Screen.width-95*k),
            Mathf.Clamp(pos.y+y*k,40*k,Screen.height-40*k));
        panel.localScale=Vector3.one*k*(.82f+.39f*Mathf.Sin(Mathf.Min(1,t*3.8f)*Mathf.PI));
        fade.alpha=Mathf.Clamp01(t*22)*Mathf.Clamp01((1-t)*3.6f);
    }
}
