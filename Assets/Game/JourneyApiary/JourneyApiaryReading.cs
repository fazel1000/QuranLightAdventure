using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed partial class JourneyApiary
{
    Canvas panel;
    CanvasGroup fade;
    RawImage card;
    Button exitButton;
    float pageTime;
    int page;
    float priorSpeed;
    bool pausedForVerses;
    int closedFrame=-1;
    [Header("Surah An-Nahl")]
    [Range(6,30)] public float verse68Seconds=10;
    [Range(8,40)] public float verse69Seconds=15;
    bool IsReading=>panel && panel.gameObject.activeSelf;
    readonly List<RaycastResult> hits=new List<RaycastResult>();

    void CheckTap()
    {
        if(Time.frameCount==closedFrame)return;
        Vector2 point;
#if ENABLE_INPUT_SYSTEM
        var touch=Touchscreen.current;
        bool released=false;
        point=Vector2.zero;
        if(touch!=null)
        {
            foreach(var finger in touch.touches)
            {
                if(!finger.press.wasReleasedThisFrame)continue;
                Vector2 end=finger.position.ReadValue();
                float slop=Mathf.Max(36,Screen.height*.05f);
                if((end-finger.startPosition.ReadValue()).sqrMagnitude>slop*slop)continue;
                point=end;released=true;break;
            }
        }
        if(!released)
        {
            if(Mouse.current==null || !Mouse.current.leftButton.wasReleasedThisFrame)return;
            point=Mouse.current.position.ReadValue();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if(Input.touchCount>0)
        {
            var t=Input.GetTouch(0);
            if(t.phase!=TouchPhase.Ended)return;
            point=t.position;
        }
        else if(Input.GetMouseButtonUp(0))point=Input.mousePosition;
        else return;
#else
        return;
#endif
        if(!view.pixelRect.Contains(point))return;
        Ray ray=view.ScreenPointToRay(point);
        // Use local model volumes, independent of trigger settings and decorative foliage.
        Vector3 o=hive.InverseTransformPoint(ray.origin);
        Vector3 dir=hive.InverseTransformVector(ray.direction).normalized;
        bool onHive=false;
        for(int i=0;i<3;i++)
        {
            Vector3 toCenter=Vector3.up*(i==0? .53f:i==1?1.04f:1.59f)-o;
            float radius=i==0?1.11f:i==1? .99f:.78f;
            float along=Vector3.Dot(toCenter,dir);
            if(along>0 && (toCenter-dir*along).sqrMagnitude<=radius*radius){onHive=true;break;}
        }
        bool onJar=JarHit(ray);
        onHive=onHive && player && Vector3.Distance(player.position,Center)<=interactionDistance;
        if(!onJar && !onHive)return;
        if(EventSystem.current)
        {
            var e=new PointerEventData(EventSystem.current){position=point};
            EventSystem.current.RaycastAll(e,hits);
            foreach(var h in hits)if(h.gameObject.GetComponentInParent<Selectable>())return;
        }
        if(onJar && (!onHive || (ray.origin-JarCenter).sqrMagnitude<(ray.origin-Center).sqrMagnitude))
        {BeginHoney();return;}
        OpenReading();
    }
    [ContextMenu("Preview Nahl verses in Play Mode")]
    void OpenReading()
    {
        if(tasting || !Application.isPlaying || !isActiveAndEnabled || IsReading || !hive)return;
        if(!panel)BuildPanel();
        panel.gameObject.SetActive(true);
        fade.alpha=0;
        ShowVerse(0);
        ReadPage();
        if(!IsReading)return;
        priorSpeed=Time.timeScale;
        pausedForVerses=priorSpeed>0;
        if(pausedForVerses)Time.timeScale=0;
        if(tap && tap.clip){tap.volume=soundVolume;tap.Play();}
        EmitHoney();
    }
    T UI<T>(Transform parent,string id) where T:Graphic
    {
        var g=new GameObject(id,typeof(RectTransform),typeof(CanvasRenderer),typeof(T));
        g.transform.SetParent(parent,false);
        return g.GetComponent<T>();
    }
    void BuildPanel()
    {
        var root=new GameObject("Surah An-Nahl",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup),typeof(GraphicRaycaster));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,gameObject.scene);
        panel=root.GetComponent<Canvas>();panel.renderMode=RenderMode.ScreenSpaceOverlay;panel.sortingOrder=32760;
        fade=root.GetComponent<CanvasGroup>();
        var bg=UI<Image>(root.transform,"Dismiss");
        bg.color=new Color(.016f,.065f,.055f,.82f);
        var r=bg.rectTransform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
        bg.gameObject.AddComponent<Button>().onClick.AddListener(Close);
        card=UI<RawImage>(root.transform,"Tap for next verse");
        card.gameObject.AddComponent<Button>().onClick.AddListener(NextPage);
        var close=UI<Image>(root.transform,"Close");
        close.color=new Color(.02f,.12f,.13f,.94f);
        exitButton=close.gameObject.AddComponent<Button>();exitButton.onClick.AddListener(Close);
        for(int i=-1;i<=1;i+=2)
        {
            var bar=UI<Image>(close.transform,"Cross");
            bar.raycastTarget=false;bar.color=new Color(1,.84f,.49f);
            var b=bar.rectTransform;
            b.anchorMin=new Vector2(.25f,.47f);b.anchorMax=new Vector2(.75f,.53f);
            b.sizeDelta=Vector2.zero;b.localRotation=Quaternion.Euler(0,0,i*45);
        }
    }
    void ShowVerse(int index)
    {
        page=index;pageTime=0;pulse=1;
        card.texture=Asset<Texture2D>(page==0?"Nahl68":"Nahl69");
        if(!card.texture)
        {
            Debug.LogError("Missing Resources/Apiary/Nahl"+(68+page)+".png",this);
            Close();
        }
    }
    void NextPage()
    {
        if(pageTime<.32f)return;
        if(page==0)ShowVerse(1);else Close();
    }
    void Close()
    {
        if(pausedForVerses && Time.timeScale==0 && (!menu || menu.IsGameplayActive) && !JourneyQuranReader.IsOpen)
            Time.timeScale=priorSpeed;
        pausedForVerses=false;
        if(!IsReading)return;
        closedFrame=Time.frameCount;
        panel.gameObject.SetActive(false);
    }
    void ReadPage()
    {
        if(!IsReading)return;
        pageTime+=Time.unscaledDeltaTime;
        float duration=page==0?verse68Seconds:verse69Seconds;
        float alpha=Mathf.Min(pageTime/.38f,(duration-pageTime)/.45f);
        card.color=new Color(1,1,1,Mathf.Clamp01(alpha));
        fade.alpha=Mathf.MoveTowards(fade.alpha,1,Time.unscaledDeltaTime*5);
        Rect area=Screen.safeArea;
        float width=Mathf.Min(area.width*.94f,area.height*1.37f);
        var r=card.rectTransform;
        r.sizeDelta=new Vector2(width,width*976/1792);
        r.position=area.center;
        float s=Mathf.Min(width*.114f,area.height*.115f);
        var b=(RectTransform)exitButton.transform;
        b.sizeDelta=Vector2.one*s;
        b.position=area.center+new Vector2(width*.47f,width*.27f);
        if(pageTime>=duration)NextPage();
    }
}
