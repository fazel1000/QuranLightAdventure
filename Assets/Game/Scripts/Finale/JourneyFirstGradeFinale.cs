using System;
using System.Collections;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using TMPro;
using RTLTMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

// Uses the ordered 26-step guide and the ten persistent book quizzes.
// Does not grant scores, mark quests done, or modify any of the player's rewards.
[DisallowMultipleComponent, DefaultExecutionOrder(2050)]
public sealed class JourneyFirstGradeFinale : MonoBehaviour
{
    public const string SceneName="First Grade of Elementary School";
    private const string ObjectivesKey=JourneyMinimapQuestGuide.CompletionKey;
    private const string EndKey="Finale.Completed";
    private JourneyMinimapQuestGuide guide;
    private JourneyMenuController menu;
    private Character player;
    private readonly JourneyChestQuiz[] chests=new JourneyChestQuiz[10];
    private Transform anchor, gate;
    private bool manualAnchor;
    private JourneySkyPortalArt art;
    private JourneyMinimapMarker marker;
    private VideoClip film;
    private bool objectivesFinished, unlocked, entering, armed, placementWarning, playbackFailed;
    private float announceUntil, retryAt, timeBefore;
    private bool controlBefore, stateCaptured;
    private Canvas screen;
    private GameObject banner, movieRoot;
    private RawImage movieImage;
    private Image fade;
    private RTLTextMeshPro heading, subheading, movieHeading, movieSubheading;
    private VideoPlayer video;
    private RenderTexture texture;
    private AudioSource voice;
    private readonly Dictionary<AudioSource,bool> muted=new Dictionary<AudioSource,bool>();
    private JourneyLanguageTextStyle fontStyle;
    private int chestCount, lastStep=-1, lastChests=-1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe(){SceneManager.sceneLoaded-=OnSceneLoaded;SceneManager.sceneLoaded+=OnSceneLoaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInitialScene(){OnSceneLoaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    private static void OnSceneLoaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.name!=SceneName)return;
        foreach(var existing in FindObjectsByType<JourneyFirstGradeFinale>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(existing.gameObject.scene==scene)return;
        var root=new GameObject("First Grade Finale Controller");SceneManager.MoveGameObjectToScene(root,scene);root.AddComponent<JourneyFirstGradeFinale>();
    }
    public static bool ObjectivesSaved(Scene scene)=>scene.name==SceneName && PlayerPrefs.GetInt(JourneyPlayProgress.Key(scene,ObjectivesKey),0)==1;
    private IEnumerator Start()
    {
        yield return null;
        guide=InScene<JourneyMinimapQuestGuide>();menu=InScene<JourneyMenuController>();
        var combat=InScene<JourneyPlayerCombat>();if(combat)player=combat.player;
        if(!player)foreach(var character in FindObjectsByType<Character>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(character.gameObject.scene==gameObject.scene&&character.IsPlayer){player=character;break;}
        if(!guide||!menu||!player){Debug.LogError("First Grade Finale: guide, menu or player missing.",this);enabled=false;yield break;}
        foreach(var chest in FindObjectsByType<JourneyChestQuiz>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if(chest.gameObject.scene!=gameObject.scene||chest.chestNumber<1||chest.chestNumber>10)continue;
            int i=chest.chestNumber-1;if(chests[i]&&chests[i]!=chest){Debug.LogError("Finale: duplicate chest "+chest.chestNumber,this);enabled=false;yield break;}chests[i]=chest;
        }
        foreach(var chest in chests)if(!chest){Debug.LogError("Finale: all ten numbered quiz chests must exist.",this);enabled=false;yield break;}
        film=Resources.Load<VideoClip>("JourneyFirstGradeFinale");
        if(!film)Debug.LogError("Finale: MP4 VideoClip did not import. A completion card will be shown instead.",this);
        anchor=guide.naas!=null&&guide.naas.board?guide.naas.board.transform:guide.naas?.location;
        if(!anchor)anchor=player.transform;
        // An authored anchor always takes precedence, regardless of hierarchy.
        var authoredAnchor=InScene<JourneyFinaleAnchor>();
        if(authoredAnchor){anchor=authoredAnchor.transform;manualAnchor=true;}
        else foreach(var root in gameObject.scene.GetRootGameObjects())
        {
            if(root.name=="Journey Finale Anchor"){anchor=root.transform;manualAnchor=true;break;}
        }
        foreach(var style in FindObjectsByType<JourneyLanguageTextStyle>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(style.gameObject.scene==gameObject.scene&&style.persian!=null&&style.persian.font){fontStyle=style;break;}
        BuildUI();objectivesFinished=guide.IsComplete;CreateGate(anchor.position);
        marker=gameObject.AddComponent<JourneyMinimapMarker>();marker.enabled=false;marker.icon=guide.objectiveSprite;marker.size=32f;marker.tint=new Color(1f,.83f,.34f);marker.keepOnEdge=true;
    }
    private T InScene<T>() where T:Component
    {foreach(var item in FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(item.gameObject.scene==gameObject.scene)return item;return null;}
    private bool TryGround(Vector3 p,out RaycastHit result)
    {
        result=default;float best=float.MaxValue;
        foreach(var hit in Physics.RaycastAll(p+Vector3.up*20f,Vector3.down,45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            if(!hit.collider||hit.collider.transform.IsChildOf(player.transform)||hit.normal.y<.85f||Mathf.Abs(hit.point.y-p.y)>7f)continue;
            var water=JourneyWaterVolume.FindAt(hit.point,gameObject.scene);if(water&&hit.point.y<water.SurfaceY+.42f)continue;
            float d=Mathf.Abs(hit.point.y-p.y);if(d<best){best=d;result=hit;}
        }
        return result.collider!=null;
    }
    private bool FlatClearing(Vector3 p,out Vector3 floor)
    {
        floor=default;if(!TryGround(p,out var h))return false;
        // Sample the complete courtyard footprint, avoiding cliffs, water and blocked spaces.
        for(int i=0;i<8;i++){float a=i*Mathf.PI/4;Vector3 q=h.point+new Vector3(Mathf.Cos(a)*4.1f,0,Mathf.Sin(a)*4.1f);if(!TryGround(q,out var edge)||Mathf.Abs(edge.point.y-h.point.y)>.48f)return false;}
        foreach(var c in Physics.OverlapBox(h.point+Vector3.up*3.35f,new Vector3(4.5f,3.0f,4.5f),Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            if(c&&c!=h.collider&&!(c is TerrainCollider)&&!c.transform.IsChildOf(player.transform))return false;
        floor=h.point;return true;
    }
    private void CreateGate(Vector3 origin)
    {
        if(gate)return;Physics.SyncTransforms();Vector3 pos=default;bool found=false;
        if(manualAnchor && anchor)
        {
            // Exact authored position: validation may warn, but must never choose
            // another spot or silently alter the user's placement.
            pos=anchor.position;found=true;
            if(!FlatClearing(pos,out var actualGround)||Mathf.Abs(actualGround.y-pos.y)>.25f)
                Debug.LogWarning("Finale: manual portal anchor may overlap scenery or be above/below the ground. Its exact position is preserved.",this);
        }
        foreach(float radius in new[]{11f,17f,24f,33f,45f,60f,80f})
        {
            if(found)break;
            for(int i=0;i<24;i++){float a=2*Mathf.PI*i/24;Vector3 p=origin+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius);if(FlatClearing(p,out pos)){found=true;break;}}
        }
        if(!found){if(!placementWarning){Debug.LogWarning("Finale: no dry flat clearing near Naas. Will retry around the player after completion. Optional: place a root named Journey Finale Anchor on a clear flat area.",this);placementWarning=true;}return;}
        Shader solid=Resources.Load<Shader>("JourneySkyPortalArt"), veil=Resources.Load<Shader>("JourneySkyPortalSurface");
        if(!solid||!veil){Debug.LogError("Finale: portal shaders missing.",this);return;}
        var go=new GameObject("Gate of the Other Heavens");SceneManager.MoveGameObjectToScene(go,gameObject.scene);gate=go.transform;gate.position=pos;
        if(manualAnchor&&anchor)gate.rotation=Quaternion.Euler(0,anchor.eulerAngles.y,0);
        else {Vector3 flat=Vector3.ProjectOnPlane(origin-pos,Vector3.up);if(flat.sqrMagnitude>.01f)gate.rotation=Quaternion.LookRotation(flat);}
        art=new JourneySkyPortalArt(gate,solid,veil);Debug.Log("Finale: Gate placed on verified terrain at "+pos,this);
    }
    private void Update()
    {
        if(!guide||!menu||!player||entering)return;
        // Play Mode preview: Move/Rotate the authored marker to preview the real gate.
        if(manualAnchor&&anchor&&gate)gate.SetPositionAndRotation(anchor.position,Quaternion.Euler(0,anchor.eulerAngles.y,0));
        if(!objectivesFinished&&guide.IsComplete){objectivesFinished=true;PlayerPrefs.SetInt(JourneyPlayProgress.Key(gameObject.scene,ObjectivesKey),1);PlayerPrefs.Save();}
        chestCount=0;JourneyChestQuiz next=null;foreach(var chest in chests){if(chest&&chest.Completed)chestCount++;else if(!next)next=chest;}
        bool open=objectivesFinished&&chestCount==10;
        if(open&&!unlocked){unlocked=true;announceUntil=Time.unscaledTime+8f;armed=false;}
        if(open&&!gate&&menu.IsGameplayActive&&Time.unscaledTime>=retryAt){retryAt=Time.unscaledTime+6f;CreateGate(player.Feet);}
        if(art!=null)art.Animate(unlocked,Time.deltaTime,Time.time);
        if(marker){Transform destination=objectivesFinished?(next?next.transform:gate):null;marker.trackedTarget=destination;marker.enabled=destination!=null&&menu.IsGameplayActive;}
        float dist=gate?Vector3.Distance(player.Feet,gate.position):float.PositiveInfinity;
        bool gameplay=menu.IsGameplayActive&&!JourneyQuranReader.WorldSuspended&&!JourneyRadialMenu.IsOpen&&!JourneyChestQuiz.IsBusy&&!LightBrushPuzzle.IsMovementBlocked;
        UpdateBanner(gameplay&&(dist<18f||objectivesFinished&&!unlocked||unlocked&&Time.unscaledTime<announceUntil));
        if(!gameplay||!gate||!unlocked||player.IsDead||JourneyRideSession.IsOccupied||JourneyPlayerSwimming.IsSwimming||player.Driver==null||!player.Driver.IsGrounded||!player.Player.IsControllable)return;
        // Must approach from outside; equipping/unlocking while standing on it or reloading a saved pose never auto-quits.
        Vector3 local=gate.InverseTransformPoint(player.Feet);if(Mathf.Abs(local.z)>2.0f||Mathf.Abs(local.x)>2.7f)armed=true;
        if(armed&&Mathf.Abs(local.x)<1.9f&&Mathf.Abs(local.z)<.95f&&local.y>-.8f&&local.y<1.6f)StartCoroutine(PlayEnding());
    }
    private RectTransform Rect(GameObject go,Transform parent,Vector2 min,Vector2 max,Vector2 offsetsMin,Vector2 offsetsMax)
    {var r=(RectTransform)go.transform;r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;r.offsetMin=offsetsMin;r.offsetMax=offsetsMax;r.localScale=Vector3.one;return r;}
    private Image Panel(string name,Transform p,Vector2 min,Vector2 max,Color color)
    {var o=new GameObject(name,typeof(RectTransform),typeof(Image));Rect(o,p,min,max,Vector2.zero,Vector2.zero);var image=o.GetComponent<Image>();image.color=color;image.raycastTarget=false;return image;}
    private RTLTextMeshPro Text(string name,Transform p,Vector2 min,Vector2 max,float size,Color color)
    {
        var o=new GameObject(name,typeof(RectTransform),typeof(RTLTextMeshPro));Rect(o,p,min,max,Vector2.zero,Vector2.zero);
        var t=o.GetComponent<RTLTextMeshPro>();t.font=Font();t.fontSize=size;t.alignment=TextAlignmentOptions.Center;t.color=color;t.raycastTarget=false;t.enableWordWrapping=true;return t;
    }
    private TMP_FontAsset Font()
    {if(fontStyle!=null){var s=JourneyLocalization.Language==1?fontStyle.english:JourneyLocalization.Language==2?fontStyle.arabic:fontStyle.persian;if(s!=null&&s.font)return s.font;}return TMP_Settings.defaultFontAsset;}
    private void Set(RTLTextMeshPro t,string fa,string en,string ar){if(!t)return;t.font=Font();JourneyLocalizedText.Write(t,JourneyLocalization.Choose(fa,en,ar));}
    private void BuildUI()
    {
        var o=new GameObject("Finale Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));SceneManager.MoveGameObjectToScene(o,gameObject.scene);screen=o.GetComponent<Canvas>();screen.renderMode=RenderMode.ScreenSpaceOverlay;screen.sortingOrder=30000;
        var scale=o.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1600,900);scale.matchWidthOrHeight=1;
        var card=Panel("Gate progress",o.transform,new Vector2(.20f,.83f),new Vector2(.80f,.97f),new Color(.025f,.075f,.15f,.90f));banner=card.gameObject;
        Panel("Gold border",banner.transform,new Vector2(0,0),new Vector2(1,.035f),new Color(1,.73f,.23f,1));
        heading=Text("Portal heading",banner.transform,new Vector2(.025f,.47f),new Vector2(.975f,1),30,new Color(1,.84f,.46f,1));subheading=Text("Portal progress",banner.transform,new Vector2(.025f,.04f),new Vector2(.975f,.49f),23,Color.white);
        banner.SetActive(false);
        var bg=Panel("Finale cinema",o.transform,Vector2.zero,Vector2.one,Color.black);movieRoot=bg.gameObject;bg.raycastTarget=true;
        var img=new GameObject("Sky film",typeof(RectTransform),typeof(RawImage),typeof(AspectRatioFitter));Rect(img,movieRoot.transform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);movieImage=img.GetComponent<RawImage>();movieImage.raycastTarget=false;
        var fit=img.GetComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=16f/9f;
        movieHeading=Text("Finale title",movieRoot.transform,new Vector2(.07f,.38f),new Vector2(.93f,.58f),56,new Color(1,.85f,.48f,1));movieSubheading=Text("Finale subtitle",movieRoot.transform,new Vector2(.09f,.23f),new Vector2(.91f,.38f),31,Color.white);
        fade=Panel("Fade",movieRoot.transform,Vector2.zero,Vector2.one,Color.black);fade.raycastTarget=false;movieRoot.SetActive(false);
        JourneyLocalization.Changed+=RefreshLanguage;
    }
    private void RefreshLanguage(){lastStep=-1;lastChests=-1;}
    private void UpdateBanner(bool visible)
    {
        if(!banner)return;banner.SetActive(visible);if(!visible)return;
        int step=objectivesFinished?JourneyMinimapQuestGuide.TotalSteps:guide.CompletedCount;
        if(lastStep==step&&lastChests==chestCount)return;lastStep=step;lastChests=chestCount;
        if(unlocked){Set(heading,"دروازه آسمان‌ها باز شد!","THE GATE OF LIGHT IS OPEN","فُتحت بوابة النور!");Set(subheading,"به دروازه نورانی برو و وارد آسمان‌های دیگر شو","Walk through the luminous gate to continue your journey","اعبر البوابة المضيئة لتتابع رحلتك");}
        else{Set(heading,"دروازه آسمان‌ها","GATE OF THE HEAVENS","بوابة السماوات");Set(subheading,$"مأموریت‌ها: {step}/{JourneyMinimapQuestGuide.TotalSteps}   |   صندوق‌های قرآنی: {chestCount}/10",$"Activities: {step}/{JourneyMinimapQuestGuide.TotalSteps}   |   Quran chests: {chestCount}/10",$"المهام: {step}/{JourneyMinimapQuestGuide.TotalSteps}   |   الصناديق: {chestCount}/10");}
    }
    private IEnumerator PlayEnding(bool preview=false)
    {
        if(entering||(!unlocked&&!preview))yield break;entering=true;armed=false;banner.SetActive(false);
        timeBefore=Time.timeScale;controlBefore=player.Player.IsControllable;stateCaptured=true;player.Player.IsControllable=false;player.Motion.StopToDirection();RightScreenDragArea.ClearInput();Time.timeScale=0;
        foreach(var audio in FindObjectsByType<AudioSource>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(audio.gameObject.scene==gameObject.scene){muted[audio]=audio.mute;audio.mute=true;}
        movieRoot.SetActive(true);movieImage.gameObject.SetActive(true);playbackFailed=false;movieHeading.gameObject.SetActive(false);movieSubheading.gameObject.SetActive(false);fade.color=Color.black;
        if(film)
        {
            texture=new RenderTexture(960,540,0,RenderTextureFormat.ARGB32);texture.Create();movieImage.texture=texture;
            voice=gameObject.AddComponent<AudioSource>();voice.playOnAwake=false;voice.spatialBlend=0;voice.ignoreListenerPause=true;voice.volume=.8f;
            video=gameObject.AddComponent<VideoPlayer>();video.playOnAwake=false;video.source=VideoSource.VideoClip;video.clip=film;video.renderMode=VideoRenderMode.RenderTexture;video.targetTexture=texture;video.aspectRatio=VideoAspectRatio.FitInside;video.isLooping=false;video.waitForFirstFrame=true;video.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;video.audioOutputMode=VideoAudioOutputMode.AudioSource;
            video.controlledAudioTrackCount=1;video.EnableAudioTrack(0,true);video.SetTargetAudioSource(0,voice);video.errorReceived+=OnVideoError;
            video.Prepare();float deadline=Time.unscaledTime+12f;while(!video.isPrepared&&!playbackFailed&&Time.unscaledTime<deadline)yield return null;
            if(video.isPrepared&&!playbackFailed)
            {
                bool done=false;VideoPlayer.EventHandler end=v=>done=true;video.loopPointReached+=end;video.Play();float started=Time.unscaledTime;float duration=(float)Math.Max(1,film.length);
                while(!done&&!playbackFailed&&Time.unscaledTime-started<duration+8f)
                {
                    float a=Time.unscaledTime-started;fade.color=new Color(0,0,0,1-Mathf.SmoothStep(0,1,a/.7f));yield return null;
                }
                video.loopPointReached-=end;video.Stop();
            }else Debug.LogWarning("Finale: video prepare failed or timed out; using completion card.",this);
        }
        // Localized congratulatory end card, regardless of the video decoder.
        movieImage.gameObject.SetActive(false);fade.color=Color.clear;movieHeading.gameObject.SetActive(true);movieSubheading.gameObject.SetActive(true);
        Set(movieHeading,"سفر پایه اول به پایان رسید!","FIRST GRADE COMPLETE!","اكتملت رحلة الصف الأول!");Set(movieSubheading,"آسمان‌های دیگر منتظر تو هستند...","The other heavens are waiting for you...","السماوات الأخرى بانتظارك...");
        yield return new WaitForSecondsRealtime(3f);
        for(float t=0;t<1f;t+=Time.unscaledDeltaTime){fade.color=new Color(0,0,0,Mathf.Clamp01(t));yield return null;}fade.color=Color.black;
        if(preview)
        {
            CleanVideo();movieRoot.SetActive(false);RestoreState();entering=false;yield break;
        }
        PlayerPrefs.SetInt(JourneyPlayProgress.Key(gameObject.scene,EndKey),1);PlayerPrefs.Save();
        // The game's existing quit procedure saves the player pose; in the editor it stops Play, not Unity itself.
        RestoreState();menu.QuitGame();
    }
#if UNITY_EDITOR
    // Preview only: no progress changes, no automatic quit and not compiled into builds.
    [UnityEditor.MenuItem("Quran Kids/Finale/Preview Ending Film (Play Mode)")]
    private static void PreviewEndingFilm()
    {
        if(!Application.isPlaying){Debug.LogWarning("Enter Play Mode and Start Game first.");return;}
        var finale=FindFirstObjectByType<JourneyFirstGradeFinale>();
        if(!finale||!finale.menu||!finale.menu.IsGameplayActive||finale.entering){Debug.LogWarning("Start gameplay before previewing the finale.");return;}
        finale.StartCoroutine(finale.PlayEnding(true));
    }
#endif
    private void CleanVideo()
    {
        if(video){video.errorReceived-=OnVideoError;video.Stop();Destroy(video);video=null;}
        if(voice){Destroy(voice);voice=null;}
        if(texture){if(movieImage)movieImage.texture=null;texture.Release();Destroy(texture);texture=null;}
    }
    private void OnVideoError(VideoPlayer p,string message){playbackFailed=true;Debug.LogError("Finale video: "+message,this);}
    private void RestoreState()
    {if(!stateCaptured)return;stateCaptured=false;Time.timeScale=timeBefore;if(player&&player.Player!=null)player.Player.IsControllable=controlBefore;foreach(var item in muted)if(item.Key)item.Key.mute=item.Value;muted.Clear();}
    private void OnDestroy()
    {JourneyLocalization.Changed-=RefreshLanguage;RestoreState();CleanVideo();if(screen)Destroy(screen.gameObject);if(art!=null)art.Dispose();if(gate)Destroy(gate.gameObject);}
}
