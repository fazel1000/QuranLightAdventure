using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using RTLTMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

// One silent shared video, three complete localized stereo mixes (music + game sounds + narration).
// Replay once on every application/Play Mode launch; no persistent first-install flag.
[DisallowMultipleComponent, DefaultExecutionOrder(2100)]
public sealed class JourneyOpeningFilmSplit : MonoBehaviour
{
    private const string SceneName="First Grade of Elementary School";
    private static bool playedThisLaunch;
    private static JourneyOpeningFilmSplit active;
    public static bool IsPlaying => active != null;
    private VideoClip film;
    private AudioClip mixedAudio;
    private VideoPlayer video;
    private AudioSource voice;
    private Canvas overlay;
    private GameObject overlayObject;
    private RawImage screen;
    private RenderTexture texture;
    private Button skip;
    private RTLTextMeshPro skipText;
    private bool skipped, failed, finished, appPaused, wasPlaying;
    private readonly Dictionary<AudioSource,bool> muted=new Dictionary<AudioSource,bool>();
    private float muteScan;
    private static readonly string[] LanguageCodes={"fa","en","ar"};

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic(){active=null;playedThisLaunch=false;}

    public static void PlayIfNeeded(JourneyMenuController source,int language){TryPlay(source,language,false);}
    private static void TryPlay(JourneyMenuController source,int language,bool asPreview)
    {
        if(!source||source.gameObject.scene.name!=SceneName||active||source.IsFirstLanguageOpen||source.IsGameplayActive)return;
        if(!asPreview&&playedThisLaunch)return;
        language=Mathf.Clamp(language,0,2);
        var clip=Resources.Load<VideoClip>("JourneyOriginalOpeningFilm");
        var speech=Resources.Load<AudioClip>("JourneyOriginalIntroAudio_"+LanguageCodes[language]);
        if(!clip||!speech){Debug.LogError("Opening film: missing shared film or localized audio mix for "+LanguageCodes[language]+". Menu remains usable.",source);return;}
        var go=new GameObject("Journey Opening Film");SceneManager.MoveGameObjectToScene(go,source.gameObject.scene);
        var opening=go.AddComponent<JourneyOpeningFilmSplit>();active=opening;opening.film=clip;opening.mixedAudio=speech;if(!asPreview)playedThisLaunch=true;
        opening.StartCoroutine(opening.Play());
    }

    private void SuppressOtherAudio()
    {
        foreach(var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if(!a||a==voice||a.gameObject.scene!=gameObject.scene)continue;
            if(!muted.ContainsKey(a))muted.Add(a,a.mute);
            a.mute=true;
        }
    }
    private IEnumerator Play()
    {
        BuildOverlay();
        texture=new RenderTexture(1280,720,0,RenderTextureFormat.ARGB32);texture.name="Journey opening video";texture.Create();screen.texture=texture;screen.enabled=false;
        voice=gameObject.AddComponent<AudioSource>();voice.playOnAwake=false;voice.spatialBlend=0;voice.volume=1;voice.ignoreListenerPause=true;voice.clip=mixedAudio;
        SuppressOtherAudio();
        video=gameObject.AddComponent<VideoPlayer>();video.playOnAwake=false;video.source=VideoSource.VideoClip;video.clip=film;
        video.renderMode=VideoRenderMode.RenderTexture;video.targetTexture=texture;video.aspectRatio=VideoAspectRatio.FitInside;video.isLooping=false;
        video.waitForFirstFrame=true;video.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;video.audioOutputMode=VideoAudioOutputMode.None;
        video.errorReceived+=OnError;video.loopPointReached+=OnEnded;
        mixedAudio.LoadAudioData();
        video.Prepare();float elapsed=0;
        while((!video.isPrepared||mixedAudio.loadState!=AudioDataLoadState.Loaded)&&!failed&&!skipped&&elapsed<15f)
        {
            if(!appPaused)elapsed+=Mathf.Min(.25f,Time.unscaledDeltaTime);yield return null;
        }
        if(skipped){Complete();yield break;}
        if(!video.isPrepared||mixedAudio.loadState!=AudioDataLoadState.Loaded||failed){Debug.LogWarning("Opening film failed to prepare; returning to menu.",this);Complete();yield break;}
        while(appPaused&&!skipped&&!failed)yield return null;
        if(skipped||failed){Complete();yield break;}
        // Black until the first decoded frame; no gameplay input passes through the overlay.
        video.Play();bool audioStarted=false;float watchdog=0,stalled=0,sync=0;double before=-1;
        while(!finished&&!failed&&!skipped)
        {
            float dt=Mathf.Min(.25f,Time.unscaledDeltaTime);
            if(!appPaused)
            {
                watchdog+=dt;sync+=dt;
                if(Time.unscaledTime>=muteScan){muteScan=Time.unscaledTime+.6f;SuppressOtherAudio();}
                if(video.isPlaying&&video.frame>=0&&video.time>=0)
                {
                    if(!audioStarted){screen.enabled=true;SeekAudio(video.time);voice.Play();audioStarted=true;}
                    else if(sync>.8f&&video.time<mixedAudio.length-.15f&&(!voice.isPlaying||Math.Abs(voice.timeSamples/(double)mixedAudio.frequency-video.time)>.32))
                    {SeekAudio(video.time);if(!voice.isPlaying)voice.Play();}
                    if(sync>.8f)sync=0;
                }
                if(Math.Abs(video.time-before)>.02){before=video.time;stalled=0;}else stalled+=dt;
                if(watchdog>film.length+18||stalled>12){failed=true;Debug.LogWarning("Opening film decoder timed out; returning to menu.",this);}
            }
            yield return null;
        }
        Complete();
    }
    // Audio samples give more precise synchronization for compressed clips.
    private void SeekAudio(double seconds)
    {voice.timeSamples=Mathf.Clamp((int)Math.Round(seconds*mixedAudio.frequency),0,Mathf.Max(0,mixedAudio.samples-1));}
    private void OnEnded(VideoPlayer p){finished=true;}
    private void OnError(VideoPlayer p,string message){failed=true;Debug.LogError("Opening film video: "+message,this);}
    private void OnApplicationPause(bool paused)
    {
        appPaused=paused;
        if(!video||!video.isPrepared)return;
        if(paused){wasPlaying=video.isPlaying;if(wasPlaying){video.Pause();voice.Pause();}}
        else if(wasPlaying&&!skipped&&!failed&&!finished){video.Play();if(voice&&screen&&screen.enabled){SeekAudio(video.time);voice.UnPause();}}
    }

    private static RectTransform Rect(GameObject go,Transform p,Vector2 min,Vector2 max)
    {var t=(RectTransform)go.transform;t.SetParent(p,false);t.anchorMin=min;t.anchorMax=max;t.offsetMin=t.offsetMax=Vector2.zero;t.localScale=Vector3.one;return t;}
    private void BuildOverlay()
    {
        overlayObject=new GameObject("Opening Film Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));SceneManager.MoveGameObjectToScene(overlayObject,gameObject.scene);
        overlay=overlayObject.GetComponent<Canvas>();overlay.renderMode=RenderMode.ScreenSpaceOverlay;overlay.sortingOrder=32000;
        var scaler=overlayObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=1;
        var black=new GameObject("Cinema Backdrop",typeof(RectTransform),typeof(Image));Rect(black,overlay.transform,Vector2.zero,Vector2.one);var backdrop=black.GetComponent<Image>();backdrop.color=Color.black;backdrop.raycastTarget=true;
        var frame=new GameObject("Shared Opening Film",typeof(RectTransform),typeof(RawImage),typeof(AspectRatioFitter));Rect(frame,black.transform,Vector2.zero,Vector2.one);screen=frame.GetComponent<RawImage>();screen.raycastTarget=false;var fit=frame.GetComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=16f/9f;
        // A small optional skip control; localized text is UI only, the film never changes.
        var btn=new GameObject("Skip opening",typeof(RectTransform),typeof(Image),typeof(Button));var rt=Rect(btn,black.transform,new Vector2(.76f,.025f),new Vector2(.98f,.10f));
        var bg=btn.GetComponent<Image>();bg.color=new Color(.025f,.075f,.15f,.90f);skip=btn.GetComponent<Button>();skip.targetGraphic=bg;skip.navigation=new Navigation{mode=Navigation.Mode.None};skip.onClick.AddListener(()=>skipped=true);
        var label=new GameObject("Skip label",typeof(RectTransform),typeof(RTLTextMeshPro));Rect(label,btn.transform,Vector2.zero,Vector2.one);skipText=label.GetComponent<RTLTextMeshPro>();skipText.alignment=TextAlignmentOptions.Center;skipText.fontSize=26;skipText.color=new Color(1f,.86f,.55f,1f);skipText.raycastTarget=false;
        foreach(var style in FindObjectsByType<JourneyLanguageTextStyle>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if(style.gameObject.scene!=gameObject.scene)continue;
            var lang=JourneyLocalization.Language==1?style.english:JourneyLocalization.Language==2?style.arabic:style.persian;
            if(lang!=null&&lang.font){skipText.font=lang.font;break;}
        }
        JourneyLocalizedText.Write(skipText,JourneyLocalization.Choose("رد کردن فیلم","Skip intro","تخطي المقدمة"));
    }
    private void Complete()
    {
        Cleanup();Destroy(gameObject);
    }
    private void Cleanup()
    {
        if(video){video.errorReceived-=OnError;video.loopPointReached-=OnEnded;video.Stop();}
        if(voice)voice.Stop();
        foreach(var a in muted)if(a.Key)a.Key.mute=a.Value;muted.Clear();
        if(screen)screen.texture=null;if(texture){texture.Release();Destroy(texture);texture=null;}
        if(overlayObject){overlayObject.SetActive(false);Destroy(overlayObject);overlayObject=null;}
        if(active==this)active=null;
    }
    private void OnDestroy(){Cleanup();}
#if UNITY_EDITOR
    [UnityEditor.MenuItem("Quran Kids/Opening Film/Preview Original Film (Play Mode)")]
    private static void Preview()
    {
        if(!Application.isPlaying){Debug.LogWarning("Enter Play Mode and choose a language first.");return;}
        var m=FindFirstObjectByType<JourneyMenuController>();if(!m||m.IsFirstLanguageOpen||m.IsGameplayActive){Debug.LogWarning("Preview is available from the main menu after language selection.");return;}
        TryPlay(m,(int)m.SelectedLanguage,true);
    }
#endif
}
