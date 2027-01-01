using System;
using System.Collections.Generic;
using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// One scene, one set of gameplay services. Desktop changes presentation/input,
// not the authored mobile layout, its saved controls or scene objects.
[DisallowMultipleComponent, RequireComponent(typeof(JourneyMenuController))]
[DefaultExecutionOrder(-2000)]
public sealed class JourneyPlatformControls : MonoBehaviour
{
    public enum Preview { Auto, Mobile, Desktop }
    [Tooltip("Editor Play Mode only. A real build always uses its actual platform.")]
    public Preview editorPreview = Preview.Auto;
    [Header("Scene references")]
    public Canvas gameplayCanvas;
    [Range(.25f, 2f)] public float mouseSensitivity = 1f;

    private static JourneyPlatformControls instance;
    private JourneyMenuController menu;
    private JourneyChargedJump jump;
    private JourneyPlayerCombat combat;
    private JourneyVehicleDriver car;
    private JourneyAirWaterPilot airWater;
    private JourneyFlyingCarpet carpet;
    private JourneyWardrobeRoom wardrobe;
    private JourneyDronePilot drone;
    private JourneyArk[] yards = Array.Empty<JourneyArk>();
    private JourneyArk BusyYard
    {
        get
        {
            foreach (var yard in yards)
                if (yard && yard.isActiveAndEnabled && yard.gameObject.scene == gameObject.scene && yard.DesktopBusy)
                    return yard;
            return null;
        }
    }
    private bool paused;
    private PointerEventData hover;
    private EventSystem hoverSystem;
    private JourneyOldManGuide[] oldMen;
    private JourneyBoyGuide[] boys;
    private JourneyChestQuiz[] chests;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private readonly Dictionary<RectTransform, Layout> layouts = new Dictionary<RectTransform, Layout>();
    private readonly Dictionary<Graphic, bool> dragRaycasts = new Dictionary<Graphic, bool>();
    private readonly Dictionary<RectTransform, GameObject> keyBadges = new Dictionary<RectTransform, GameObject>();
    private readonly Dictionary<GameObject, bool> mobileOnly = new Dictionary<GameObject, bool>();
    private bool desktopApplied, defenseHeld, initialized;
    private int lastSettingsLanguage = -1;
    private bool refreshAfterStart, gameplayWasActive;
    private RectTransform desktopMap, desktopButtons;
    private CanvasGroup touchGroup;
    private readonly Dictionary<Graphic,bool> desktopArt=new Dictionary<Graphic,bool>();
    private int cachedChildren=-1;
    private void CacheButtonArt(Component control)
    {
        if (!control) return;
        foreach (var graphic in control.GetComponentsInChildren<Graphic>(true))
            if (graphic && !desktopArt.ContainsKey(graphic)) desktopArt.Add(graphic,graphic.enabled);
    }
    private void CacheTouchArt()
    {
        // Capture the actual references too: the controls may be moved outside Player Buttons.
        CacheButtonArt(jump);
        if (combat)
        {
            CacheButtonArt(combat.attackButton);
            CacheButtonArt(combat.defendButton);
        }
        if (desktopButtons)
            foreach (Transform child in desktopButtons)
            {
                string id=child.name.Trim();
                if (id=="AttackButton" || id=="DefendButton" || id=="JumpButton" ||
                    id=="Throw Star Ball" || id=="Noor Pulse Button")
                    CacheButtonArt(child);
            }
        cachedChildren=desktopButtons ? desktopButtons.childCount : -1;
    }
    private void SuppressTouchArt()
    {
        if (!desktopApplied || !isActiveAndEnabled) return;
        if (desktopButtons && desktopButtons.childCount!=cachedChildren) CacheTouchArt();
        foreach (var pair in desktopArt)
            if (pair.Key && pair.Key.enabled) pair.Key.enabled=false;
    }
    private RectTransform uiRoot;
    [SerializeField,HideInInspector] private RectTransform settingsRoot;
    [SerializeField,HideInInspector] private RTLTextMeshPro settingsTitle, sensitivityText, resolutionText, fullscreenText;
    private JourneyLanguageTextStyle fontSource;
    private int lastLanguage = -1;
    private readonly Vector2Int[] resolutions = { new Vector2Int(1280,720), new Vector2Int(1366,768), new Vector2Int(1600,900), new Vector2Int(1920,1080), new Vector2Int(2560,1440), new Vector2Int(3840,2160) };
    private const string SensitivityKey = "JourneyOfLight.Desktop.MouseSensitivity";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { instance = null; }

    private bool Desktop
    {
        get
        {
#if UNITY_EDITOR
            if (editorPreview != Preview.Auto) return editorPreview == Preview.Desktop;
            return UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.StandaloneWindows ||
                   UnityEditor.EditorUserBuildSettings.activeBuildTarget == UnityEditor.BuildTarget.StandaloneWindows64;
#else
            return Application.platform == RuntimePlatform.WindowsPlayer;
#endif
        }
    }

    public static bool IsInstalled => instance != null && instance.isActiveAndEnabled;
    public static bool IsDesktop => IsInstalled && instance.Desktop;
    private static bool KeyboardFocused
    {
        get
        {
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (!selected) return false;
            var tmp = selected.GetComponentInParent<TMP_InputField>();
            if (tmp && tmp.isFocused) return true;
            var legacy = selected.GetComponentInParent<InputField>();
            return legacy && legacy.isFocused;
        }
    }
    private bool Modal => JourneyQuranReader.IsOpen || JourneyChestQuiz.IsBusy || JourneyOpeningFilmSplit.IsPlaying ||
        JourneyRadialMenu.IsOpen || BusyYard || (wardrobe && wardrobe.IsOpen);
    private bool Gameplay => !mapOpen && !paused && Application.isFocused && Time.timeScale > 0f && menu && menu.IsGameplayActive &&
        !Modal && !KeyboardFocused;
    public static bool CanNavigate => IsDesktop && instance.Gameplay && !LightBrushPuzzle.IsMovementBlocked;
    public static bool KeyHeld(Key key) => CanNavigate && Keyboard.current != null && Down(Keyboard.current,instance.Bound(key));
    public static bool KeyPressed(Key key) => CanNavigate && Keyboard.current != null && Press(Keyboard.current,instance.Bound(key));

    // Binding IDs are stable across languages. The same movement keys also drive vehicles.
    private const string MapPreference = "JourneyOfLight.Windows.Keys.1";
    private static readonly Key[] Factory =
    {
        Key.W, Key.S, Key.A, Key.D, Key.Space, Key.E, Key.R,
        Key.Q, Key.F, Key.LeftShift, Key.LeftCtrl, Key.Tab, Key.H, Key.Escape
    };
    private Key[] bindings = (Key[])Factory.Clone();
    private Key[] draft;
    private int listening = -1, mapLanguage = -1;
    private bool mapOpen;
    private enum Help { Timed, Pinned, Hidden }
    private Help helpMode;
    [SerializeField,HideInInspector] private RectTransform mapPanel, previousDesktop, backDesktop;
    [SerializeField,HideInInspector] private bool authoredSettings;
    [SerializeField,HideInInspector] private int panelLayoutVersion;
    [SerializeField,HideInInspector] private bool savedRtl;
    private bool wiredSettings;
    private Color[] baseCap, baseKey, baseResolution;
    [SerializeField,HideInInspector] private RectTransform fitRoot;
    [SerializeField,HideInInspector] private RTLTextMeshPro secondTitle, mapTitle, mapHint, saveText, cancelText, resetText;
    [SerializeField,HideInInspector] private RTLTextMeshPro[] rowNames = new RTLTextMeshPro[Factory.Length];
    [SerializeField,HideInInspector] private RTLTextMeshPro[] rowKeys = new RTLTextMeshPro[Factory.Length];
    [SerializeField,HideInInspector] private Image[] rowCaps = new Image[Factory.Length];
    private static readonly Color Teal = new Color(.08f,.30f,.33f,1f);
    private static readonly Color Amber = new Color(1f,.81f,.41f,1f);

    private static Key Canon(Key key) => key == Key.RightShift ? Key.LeftShift : key == Key.RightCtrl ? Key.LeftCtrl : key;
    private static Key Mirror(Key key) => key == Key.LeftShift ? Key.RightShift : key == Key.LeftCtrl ? Key.RightCtrl : key;
    private static bool AllowedKey(Key key)
    {
        int k = (int)key;
        return (k >= (int)Key.A && k <= (int)Key.Z) ||
            key == Key.Digit0 || (k >= (int)Key.Digit1 && k <= (int)Key.Digit9) ||
            (k >= (int)Key.F1 && k <= (int)Key.F12 && key != Key.F8 && key != Key.F4) ||
            key == Key.Space || key == Key.Tab || key == Key.LeftShift || key == Key.LeftCtrl ||
            key == Key.Backspace || key == Key.Minus || key == Key.Equals ||
            key == Key.Comma || key == Key.Period || key == Key.Slash;
    }
    private static string KeyName(Key key)
    {
        switch (key)
        {
            case Key.LeftShift: return "Shift";
            case Key.LeftCtrl: return "Ctrl";
            case Key.Escape: return "Esc";
            case Key.Backspace: return "Back";
            case Key.Minus: return "-";
            case Key.Equals: return "=";
            case Key.Comma: return ",";
            case Key.Period: return ".";
            case Key.Slash: return "/";
        }
        string name = key.ToString();
        return name.StartsWith("Digit",StringComparison.Ordinal) ? name.Substring(5) : name;
    }
    private Key Bound(Key id)
    {
        int i = Array.IndexOf(Factory,Canon(id));
        return i < 0 ? id : bindings[i];
    }
    private static bool Down(Keyboard k, Key key) => k[key].isPressed ||
        (Mirror(key) != key && k[Mirror(key)].isPressed);
    private static bool Press(Keyboard k, Key key) => k[key].wasPressedThisFrame ||
        (Mirror(key) != key && k[Mirror(key)].wasPressedThisFrame);
    private static bool Released(Keyboard k, Key key) => !Down(k,key) &&
        (k[key].wasReleasedThisFrame || (Mirror(key) != key && k[Mirror(key)].wasReleasedThisFrame));
    private void LoadMap()
    {
        string[] words = PlayerPrefs.GetString(MapPreference,"").Split(',');
        if (words.Length != Factory.Length) return;
        var loaded = new Key[words.Length];
        for (int i=0; i<words.Length; i++)
        {
            if (!int.TryParse(words[i],out int code)) return;
            var key = (Key)code;
            if ((!AllowedKey(key) && !(key==Key.Escape && Factory[i]==Key.Escape)) ||
                Array.IndexOf(loaded,key,0,i)>=0) return;
            loaded[i]=key;
        }
        bindings = loaded;
    }
    private string Legend(string id)
    {
        if (id=="WASD")
        {
            string top=KeyName(Bound(Key.W))+" "+KeyName(Bound(Key.A));
            string bottom=KeyName(Bound(Key.S))+" "+KeyName(Bound(Key.D));
            return top+(top.Length+bottom.Length>7?"\n":" ")+bottom;
        }
        if (id=="W / S") return KeyName(Bound(Key.W))+" / "+KeyName(Bound(Key.S));
        if (id=="A / D") return KeyName(Bound(Key.A))+" / "+KeyName(Bound(Key.D));
        for (int i=0;i<Factory.Length;i++) if (KeyName(Factory[i])==id) return KeyName(bindings[i]);
        return id;
    }
    private void EnglishKey(RTLTextMeshPro label,string text)
    {
        if (latinFont) label.font=latinFont;
        label.Farsi=false; label.ForceFix=false; label.text=text;
    }
    private static void Clickable(RectTransform rect,Action callback=null)
    {
        var image=rect.GetComponent<Image>();
        image.raycastTarget=true;
        var button=rect.gameObject.AddComponent<Button>();
        button.targetGraphic=image;
        button.navigation=new Navigation {mode=Navigation.Mode.None};
        if (callback!=null) button.onClick.AddListener(()=>callback());
    }
    private bool GuideVisible => helpMode==Help.Pinned ||
        (helpMode==Help.Timed && hintStarted>=0 && Time.unscaledTime-hintStarted<HintDuration);
    private void ToggleGuide()
    {
        if (!Gameplay) return;
        helpMode=GuideVisible ? Help.Hidden : Help.Pinned;
        UpdateGuide();
    }
    private static string Local(string fa,string en,string ar) => JourneyLocalization.Choose(fa,en,ar);
    private static string ActionName(int index)
    {
        switch (index)
        {
            case 0:return Local("جلو و گاز","Forward / gas","تقدم وتسارع");
            case 1:return Local("عقب و ترمز","Back / brake","رجوع وفرامل");
            case 2:return Local("حرکت به چپ","Move left","تحرك يسارا");
            case 3:return Local("حرکت به راست","Move right","تحرك يمينا");
            case 4:return Local("پرش و صعود","Jump / ascend","قفز وصعود");
            case 5:return Local("تعامل و سوار شدن","Interact / ride","تفاعل وركوب");
            case 6:return Local("حمله و پرتاب توپ","Attack / throw","هجوم ورمي الكرة");
            case 7:return Local("دفاع با سپر","Defend","دفاع بالدرع");
            case 8:return Local("شلیک نور","Light pulse","إطلاق النور");
            case 9:return Local("نیترو","Boost","تسريع");
            case 10:return Local("نزول","Descend","نزول");
            case 11:return Local("منوی شعاعی","Radial Menu","القائمة الدائرية");
            case 12:return Local("راهنمای کلیدها","Key guide","دليل المفاتيح");
            default:return Local("منو و بازگشت","Menu / back","القائمة والرجوع");
        }
    }
    private JourneySettingsPages pages;
    [SerializeField,HideInInspector] private RectTransform nextDesktop;
    private Image keySkin;
    [SerializeField,HideInInspector] private Image[] resolutionButtons;
    private static readonly Color Ink=new Color(.125f,.125f,.125f);
    private RectTransform Skin(RectTransform parent,string id,Image source,float w,float h,float x,float y)
    {
        var r=Box(parent,id,w,h,x,y,Color.white);
        var image=r.GetComponent<Image>();
        image.sprite=source.sprite;
        image.type=source.type;
        image.color=source.color;
        image.material=source.material;
        image.pixelsPerUnitMultiplier=source.pixelsPerUnitMultiplier;
        return r;
    }
    private RTLTextMeshPro PaperButton(RectTransform parent,string id,float x,float y,float width,float height)
    {
        var r=Skin(parent,id,keySkin,width,height,x,y);
        Clickable(r);
        var label=Label(r,"Label",28,new Vector2(width-48,height-16),new Vector2(24,8));
        label.color=Ink;
        return label;
    }
    private RectTransform Arrow(RectTransform parent,Button original,string id)
    {
        var src=(RectTransform)original.transform;
        var r=Skin(parent,id,original.GetComponent<Image>(),src.sizeDelta.x,src.sizeDelta.y,0,0);
        r.anchorMin=src.anchorMin; r.anchorMax=src.anchorMax;
        r.pivot=src.pivot; r.anchoredPosition=src.anchoredPosition;
        r.localRotation=src.localRotation; r.localScale=src.localScale;
        Clickable(r);
        return r;
    }
    private RTLTextMeshPro Heading(RectTransform board)
    {
        return Label(board,"Heading",36,new Vector2(450,61),new Vector2(65,735));
    }
    private void CreateMap(RectTransform first,RectTransform second)
    {
        mapTitle=Heading(first);
        secondTitle=Heading(second);
        mapHint=Label(mapPanel,"Hint",27,new Vector2(1630,55),new Vector2(65,94));
        var shadow=mapHint.gameObject.AddComponent<UnityEngine.UI.Shadow>();
        shadow.effectDistance=new Vector2(1,-2);
        for(int i=0;i<Factory.Length;i++)
        {
            var row=Skin(i<7 ? first : second,"Binding "+i,keySkin,470,87,55,636-88*(i%7));
            Clickable(row);
            rowNames[i]=Label(row,"Action",27,new Vector2(296,67),new Vector2(25,10));
            rowNames[i].color=Ink;
            var cap=Box(row,"Keycap",110,60,332,13,Teal);
            rowCaps[i]=cap.GetComponent<Image>();
            rowKeys[i]=Label(cap,"Key",25,cap.sizeDelta,Vector2.zero);
        }
        resetText=PaperButton(mapPanel,"Defaults",130,2,420,90);
        cancelText=PaperButton(mapPanel,"Cancel",670,2,420,90);
        saveText=PaperButton(mapPanel,"Save",1210,2,420,90);
    }
    private void PositionBinding(int index,bool rtl)
    {
        var frame=(RectTransform)rowNames[index].transform.parent;
        // White frame and key are independent hit areas, both handled by this row's Button.
        frame.anchoredPosition=new Vector2(rtl?177:55,frame.anchoredPosition.y);
        rowCaps[index].rectTransform.anchoredPosition=new Vector2(rtl?-122:366,14);
    }
    private static void FooterSize(RTLTextMeshPro label,float x)
    {
        var frame=(RectTransform)label.transform.parent;
        frame.sizeDelta=new Vector2(520,118);
        frame.anchoredPosition=new Vector2(x,0);
        label.rectTransform.sizeDelta=new Vector2(432,70);
        label.rectTransform.anchoredPosition=new Vector2(44,24);
        label.fontSizeMax=32;
    }
    private void UpgradePanelLayout()
    {
        if (!settingsRoot || panelLayoutVersion>=1) return;
        savedRtl=JourneyLocalization.Language!=1;
        for (int i=0;i<rowNames.Length;i++)
        {
            var frame=(RectTransform)rowNames[i].transform.parent;
            frame.sizeDelta=new Vector2(348,87);
            rowNames[i].rectTransform.sizeDelta=new Vector2(268,55);
            rowNames[i].rectTransform.anchoredPosition=new Vector2(40,16);
            rowCaps[i].rectTransform.sizeDelta=new Vector2(104,59);
            rowCaps[i].raycastTarget=true;
            rowKeys[i].rectTransform.sizeDelta=rowCaps[i].rectTransform.sizeDelta;
            PositionBinding(i,savedRtl);
        }
        FooterSize(resetText,30);
        FooterSize(cancelText,620);
        FooterSize(saveText,1210);
        mapHint.rectTransform.anchoredPosition=new Vector2(65,110);
        mapHint.rectTransform.sizeDelta=new Vector2(1630,42);
        mapHint.fontSizeMax=24;
        for (int i=0;i<resolutionButtons.Length;i++)
        {
            var label=resolutionButtons[i].GetComponentInChildren<RTLTextMeshPro>(true);
            if (!label) continue;
            label.rectTransform.anchoredPosition=new Vector2(28,23);
            label.rectTransform.sizeDelta=new Vector2(175,52);
            label.enableAutoSizing=true;
            label.fontSizeMin=13;
            label.fontSizeMax=23;
            label.lineSpacing=-8;
        }
        Caption(rowNames[11],ActionName(11));
        panelLayoutVersion=1;
    }

    private void LeavePage()
    {
        if (pages.Sliding) return;
        listening=-1;
        pages.Previous();
    }
    private void SetDesktopPage(bool active)
    {
        if (!pages) return;
        // JourneySettingsPages owns visibility of the authored Right Arrow.
        pages.SetDesktopPage(active && wiredSettings ? settingsRoot : null);
    }
    internal void EnsureDesktopSettings()
    {
        if (!initialized || !Desktop || !isActiveAndEnabled) return;
        if (!wiredSettings || !settingsRoot) PrepareDesktopPage();
        else SetDesktopPage(true);
    }
    private void OpenMap()
    {
        if (!Desktop || !menu.IsSettingsOpen) return;
        if (mapOpen) return;
        ReleaseHeld();
        draft=(Key[])bindings.Clone();
        mapOpen=true; listening=-1;
        pendingSize=-1;
        pendingMode=Screen.fullScreenMode;
        pendingSensitivity=mouseSensitivity;
        RefreshSettings();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        FitMap();
        PaintMap();
    }
    private void FitMap()
    {
        Rect area=settingsRoot.rect;
        if (area.width>260f && area.height>0f)
            fitRoot.localScale=Vector3.one*Mathf.Min((area.width-260f)/1760f,area.height/1050f);
    }
    private void PaintMap(string note=null)
    {
        mapLanguage=JourneyLocalization.Language;
        Caption(mapTitle,Local("حرکت و تعامل","Movement & actions","الحركة والتفاعل"));
        Caption(secondTitle,Local("کلیدهای دیگر","More controls","مفاتيح أخرى"));
        Caption(mapHint,note ?? (listening>=0 ?
            Local("کلید جدید را بزن یا برای لغو کلید خروج را بزن","Press a key or Esc to cancel","اضغط مفتاحا جديدا أو مفتاح الخروج للإلغاء") :
            Local("یک ردیف را انتخاب کن. کلیدهای تکراری با هم جابه‌جا می‌شوند.","Select a row. Choosing an assigned key swaps the two bindings.","اختر صفا. عند تكرار المفتاح يتم تبديل المفتاحين.")));
        Caption(resetText,Local("پیش‌فرض‌ها","Defaults","الإعدادات الأصلية"));
        Caption(cancelText,Local("لغو","Cancel","إلغاء"));
        Caption(saveText,Local("ذخیره","Save","حفظ"));
        for(int i=0;i<draft.Length;i++)
        {
            if (savedRtl!=(mapLanguage!=1)) PositionBinding(i,mapLanguage!=1);
            Caption(rowNames[i],ActionName(i));
            rowCaps[i].color=listening==i ? Amber : baseCap==null ? Teal : baseCap[i];
            rowKeys[i].color=listening==i ? Color.black : baseKey==null ? Color.white : baseKey[i];
            EnglishKey(rowKeys[i],listening==i?"...":KeyName(draft[i]));
        }
        savedRtl=mapLanguage!=1;
    }
    private void Listen(int i)
    {
        listening=listening==i?-1:i;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        PaintMap();
    }
    private void CloseMap()
    {
        listening=-1; mapOpen=false; draft=null;
    }
    private void ResetMap()
    {
        draft=(Key[])Factory.Clone();
        listening=-1;
        pendingMode=FullScreenMode.FullScreenWindow;
        pendingSensitivity=1f;
        ChooseResolution(3);
        PaintMap();
    }
    private void SaveMap()
    {
        bindings=(Key[])draft.Clone();
        PlayerPrefs.SetString(MapPreference,string.Join(",",Array.ConvertAll(bindings,k=>((int)k).ToString())));
        mouseSensitivity=pendingSensitivity;
        if (!Application.isEditor)
        {
            PlayerPrefs.SetFloat(SensitivityKey,mouseSensitivity);
            if (pendingSize>=0)
            {
                Vector2Int size=resolutions[pendingSize];
                Screen.SetResolution(size.x,size.y,pendingMode);
            }
            else if (pendingMode!=Screen.fullScreenMode) Screen.fullScreenMode=pendingMode;
        }
        PlayerPrefs.Save();
        LeavePage();
        lastContext=-1;
        ApplyLayout();
    }
    private void EditKeys(Keyboard keyboard)
    {
        if (!menu.IsSettingsOpen || !Desktop) { CloseMap();return; }
        if (!Application.isFocused || keyboard==null) return;
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            if (listening<0) LeavePage();
            else { listening=-1;PaintMap(); }
            return;
        }
        if (listening<0) return;
        foreach(var button in keyboard.allKeys)
        {
            if (!button.wasPressedThisFrame) continue;
            Key key=Canon(button.keyCode);
            if(!AllowedKey(key))
            {
                PaintMap(Local("این کلید رزرو شده است. کلید دیگری بزن.","Reserved key. Choose another.","هذا المفتاح محجوز. اختر مفتاحا آخر."));
                return;
            }
            int other=Array.IndexOf(draft,key);
            if(other>=0 && draft[listening]==Key.Escape)
            {
                PaintMap(Local("برای منو یک کلید آزاد انتخاب کن.","Choose an unused key for the menu.","اختر مفتاحا غير مستخدم للقائمة."));
                return;
            }
            bool swapped=other>=0 && other!=listening;
            if(swapped) draft[other]=draft[listening];
            draft[listening]=key;
            listening=-1;
            PaintMap(swapped?Local("دو کلید جابه‌جا شدند. برای تأیید ذخیره کن.","Bindings swapped. Save to confirm.","تم تبديل المفتاحين. اضغط حفظ للتأكيد."):null);
            return;
        }
    }

    public static Vector2 ReadMove()
    {
        if (!CanNavigate || Keyboard.current == null) return Vector2.zero;
        var k = Keyboard.current;
        float x = (Down(k,instance.Bound(Key.D)) || k.rightArrowKey.isPressed ? 1f : 0f) -
                  (Down(k,instance.Bound(Key.A)) || k.leftArrowKey.isPressed ? 1f : 0f);
        float y = (Down(k,instance.Bound(Key.W)) || k.upArrowKey.isPressed ? 1f : 0f) -
                  (Down(k,instance.Bound(Key.S)) || k.downArrowKey.isPressed ? 1f : 0f);
        return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
    }
    // One owner for cursor state. Screen-space interactions use the centre while looking.
    private bool captured;
    private JourneyRadialMenu radial;
    private int lockedFrame = -1, wheelClosedFrame = -1;
    public static bool Looking => IsDesktop && instance.captured &&
        Cursor.lockState == CursorLockMode.Locked && instance.Gameplay && instance.wheelClosedFrame!=Time.frameCount;
    public static bool WeaponAim => CanNavigate && instance.boardFrame != Time.frameCount && instance.combat && instance.combat.GameplayActive &&
        instance.combat.RangedItem;
    public static Vector2 AimPoint => IsDesktop || Mouse.current==null
        ? new Vector2(Screen.width*.5f,Screen.height*.5f) : Mouse.current.position.ReadValue();

    // Only fresh gameplay clicks count. UI buttons keep their own pointer handlers.
    public static bool FirePressed => WeaponAim && Looking && Mouse.current!=null &&
        Mouse.current.leftButton.wasPressedThisFrame && Time.frameCount!=instance.lockedFrame &&
        !instance.BlocksFire(AimPoint);
    private bool BlocksFire(Vector2 point)
    {
        if (point.x<0 || point.y<0 || point.x>=Screen.width || point.y>=Screen.height) return true;
        var system=EventSystem.current;
        if (!system) return false;
        Hovered(point);
        foreach (var hit in uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            var go=hit.gameObject;
            if (go.GetComponentInParent<Selectable>() || go.GetComponentInParent<JourneyRadialMenu>()) return true;
            if (go.GetComponentInParent<RightScreenDragArea>()) continue;
            if (ExecuteEvents.GetEventHandler<IPointerDownHandler>(go) ||
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(go) ||
                ExecuteEvents.GetEventHandler<IDragHandler>(go)) return true;
        }
        return false;
    }

    private void CaptureMouse(bool value)
    {
        if (!value && !captured && Cursor.lockState == CursorLockMode.None && Cursor.visible) return;
        if (value != captured || (value && Cursor.lockState != CursorLockMode.Locked))
        {
            lockedFrame = Time.frameCount;
            RightScreenDragArea.ClearInput();
        }
        captured = value;
        var state = value ? CursorLockMode.Locked : CursorLockMode.None;
        if (Cursor.lockState != state) Cursor.lockState = state;
        if (Cursor.visible == value) Cursor.visible = !value;
    }

    private static int letterLayer = -1;
    internal static bool IsAimTarget(Collider c)
    {
        if (letterLayer < 0) letterLayer = LayerMask.NameToLayer("Letter");
        return c.gameObject.layer == letterLayer || c.GetComponentInParent<JourneyThrowableStone>() ||
            c.GetComponentInParent<JourneyDroneLauncher>() || c.GetComponentInParent<CardBehaviour>() ||
            c.GetComponentInParent<CardGameManager>();
    }

    // The gaps between cards have no colliders. Cache a local envelope for each
    // board so shuffling and flipping do not cause the dot to flicker.
    private readonly List<(Transform root, Bounds area)> cardAreas = new List<(Transform, Bounds)>();
    private bool cardAreasReady;
    private bool AimsAtCards(Ray ray, float limit)
    {
        if (!cardAreasReady)
        {
            cardAreasReady = true;
            foreach (var manager in FindObjectsByType<CardGameManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var root = manager.cardsRoot ? manager.cardsRoot : manager.transform;
                Bounds area = default;
                bool found = false;
                foreach (var card in root.GetComponentsInChildren<CardBehaviour>(true))
                {
                    var box = card.GetComponentInChildren<BoxCollider>(true);
                    if (!box) continue;
                    for (int i = 0; i < 8; i++)
                    {
                        var sign = new Vector3((i&1)==0 ? -1 : 1, (i&2)==0 ? -1 : 1, (i&4)==0 ? -1 : 1);
                        var corner = box.center + Vector3.Scale(box.size * .5f, sign);
                        var point = root.InverseTransformPoint(box.transform.TransformPoint(corner));
                        if (!found) area = new Bounds(point, Vector3.zero);
                        else area.Encapsulate(point);
                        found = true;
                    }
                }
                if (found) cardAreas.Add((root, area));
            }
        }
        foreach (var item in cardAreas)
        {
            if (!item.root || !item.root.gameObject.activeInHierarchy) continue;
            var d = item.root.InverseTransformVector(ray.direction);
            float scale = d.magnitude;
            if (scale < 1e-6f) continue;
            var local = new Ray(item.root.InverseTransformPoint(ray.origin), d / scale);
            if (item.area.IntersectRay(local, out float dist) && dist < limit * scale) return true;
        }
        return false;
    }

    private int boardFrame = -1;
    private RectTransform boardDot;
    private Image boardCenter;

    private void UpdateBoardAim()
    {
        if (!Looking || !CanNavigate || JourneyRideSession.IsOccupied || JourneyFlyingCarpet.IsRiding ||
            !gameplayCanvas || Mouse.current == null || (radial && radial.HeldByKey)) return;
        var cam = Camera.main;
        if (!cam) return;
        var avatar = combat && combat.player ? combat.PlayerTransform : null;
        var ray = cam.ScreenPointToRay(AimPoint);
        var board = JourneyVoiceBoard.AimAt(ray, avatar, out var button, out bool hint, out float limit);
        if (AimsAtCards(ray, limit)) { board = null; button = null; hint = true; }
        if ((!board && !hint) || BlocksFire(AimPoint)) return;
        boardFrame = Time.frameCount;
        if (!boardDot)
        {
            boardDot = Box((RectTransform)gameplayCanvas.transform, "Desktop / Board aim", 10, 10, 0, 0,
                new Color(.02f,.06f,.09f,.95f));
            boardDot.anchorMin = boardDot.anchorMax = boardDot.pivot = Vector2.one * .5f;
            boardDot.anchoredPosition = Vector2.zero;
            boardDot.GetComponent<Image>().sprite = RoundBox();
            boardCenter = Box(boardDot, "Point", 6, 6, 2, 2, Color.white).GetComponent<Image>();
            boardCenter.sprite = RoundBox();
        }
        boardCenter.color = button ? new Color(1f,.81f,.16f) : Color.white;
        if (button && lockedFrame != Time.frameCount && Mouse.current.leftButton.wasPressedThisFrame)
            board.PressCollider(button);
    }

    private void SyncMouse()
    {
        bool dragging = JourneyVoiceBoard.IsPointerCaptured || JourneyStoneThrowController.IsMovementBlocked ||
            (combat && combat.stoneController && combat.stoneController.IsUsingStone) ||
            (LightBrushPuzzle.IsMovementBlocked && !JourneyPlayerCombat.IsMovementBlocked);
        var mouse=Mouse.current;
        bool available=Gameplay && mouse!=null && !dragging && !(drone && drone.IsFlying);
        bool wheel=radial && radial.HeldByKey && Application.isFocused && !paused;
        bool want=available || wheel;
        if (!wheel && want && !captured && mouse.leftButton.isPressed) want=false;
        CaptureMouse(want);
    }
    public static Vector2 ReadLookDelta()
    {
        if (!Looking || Mouse.current == null || Time.frameCount == instance.lockedFrame) return Vector2.zero;
        return Vector2.ClampMagnitude(Mouse.current.delta.ReadValue(), 160f) * instance.mouseSensitivity;
    }

    // Rotate the existing follow offset before each vehicle's obstacle sweep.
    public static Vector3 Orbit(Vector3 offset, ref Vector2 angles, bool snap)
    {
        if (!IsDesktop || snap) { angles = Vector2.zero; return offset; }
        float length = offset.magnitude;
        if (length < .001f) return offset;
        Vector2 delta = ReadLookDelta();
        angles.x = Mathf.DeltaAngle(0f, angles.x + delta.x * .12f);
        float basePitch = Mathf.Asin(Mathf.Clamp(offset.y / length, -1f, 1f)) * Mathf.Rad2Deg;
        angles.y = Mathf.Clamp(angles.y - delta.y * .095f, 3f - basePitch, 76f - basePitch);
        Vector3 right = Vector3.Cross(offset, Vector3.up).normalized;
        return Quaternion.AngleAxis(angles.x, Vector3.up) * (Quaternion.AngleAxis(angles.y, right) * offset);
    }
    private Selectable Hovered(Vector2 position)
    {
        var system = EventSystem.current;
        if (!system) return null;
        if (hover == null || hoverSystem != system)
        {
            hoverSystem = system;
            hover = new PointerEventData(system);
        }
        hover.Reset();
        hover.position = position;
        uiHits.Clear();
        system.RaycastAll(hover, uiHits);
        foreach (var hit in uiHits)
        {
            if (!(hit.module is GraphicRaycaster)) continue;
            var target = hit.gameObject.GetComponentInParent<Selectable>();
            if (target) return target;
        }
        return null;
    }

    private void Awake()
    {
        if (instance && instance != this) { enabled = false; return; }
        instance = this;
        menu = GetComponent<JourneyMenuController>();
        pages = GetComponent<JourneySettingsPages>();
        // A scene saved in preview mode must still start at the normal menu on every platform.
        if (settingsRoot) settingsRoot.gameObject.SetActive(false);
        if (nextDesktop) nextDesktop.gameObject.SetActive(false);
        mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, mouseSensitivity), .25f, 2f);
    }
    private void OnEnable()
    {
        if (instance && instance != this) { enabled = false; return; }
        instance = this;
        if (initialized) ApplyMode();
    }
    private T FindInScene<T>() where T : Component
    {
        foreach (var item in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (item.gameObject.scene == gameObject.scene) return item;
        return null;
    }
    private void Start()
    {
        // On an actual mobile build there is nothing to scan or render.
        if (!Application.isEditor && !Desktop) { enabled = false; return; }
        if (!gameplayCanvas || !gameplayCanvas.transform.Find("Player Buttons") ||
            !gameplayCanvas.transform.Find("Main Menu Panel"))
        {
            gameplayCanvas=null;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.gameObject.scene == gameObject.scene && c.transform.Find("Player Buttons") &&
                    c.transform.Find("Main Menu Panel")) { gameplayCanvas = c; break; }
        }
        if (!gameplayCanvas)
        {
            Debug.LogError("Journey Platform Controls: assign --UI/Canvas in Inspector.", this);
            enabled = false; return;
        }
        radial = FindInScene<JourneyRadialMenu>();
        drone = FindInScene<JourneyDronePilot>();
        yards = FindObjectsByType<JourneyArk>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        jump = FindInScene<JourneyChargedJump>();
        combat = FindInScene<JourneyPlayerCombat>();
        car = FindInScene<JourneyVehicleDriver>();
        airWater = FindInScene<JourneyAirWaterPilot>();
        carpet = FindInScene<JourneyFlyingCarpet>();
        wardrobe = FindInScene<JourneyWardrobeRoom>();
        oldMen = FindObjectsByType<JourneyOldManGuide>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        boys = FindObjectsByType<JourneyBoyGuide>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        chests = FindObjectsByType<JourneyChestQuiz>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        try { ResolveFonts(); }
        catch (Exception e) { Debug.LogException(e,this); }
        LoadMap();
        initialized = true;
        ApplyMode();
    }
    private void ResolveFonts()
    {
        foreach (var s in gameplayCanvas.GetComponentsInChildren<JourneyLanguageTextStyle>(true))
            if (s.persian != null && s.persian.font && s.english != null && s.english.font && s.arabic != null && s.arabic.font) { fontSource = s; break; }
        var main = FindRect("Main Menu Panel/Start");
        var startStyle = main ? main.GetComponentInChildren<JourneyLanguageTextStyle>(true) : null;
        if (startStyle && startStyle.target) menuFont = startStyle.target.font;
        if (startStyle && startStyle.english != null) latinFont = startStyle.english.font;
        if (!latinFont && fontSource) latinFont = fontSource.english.font;
    }

#if UNITY_EDITOR
    public RectTransform EditorPage => settingsRoot;
    public void UpdateEditorPage()
    {
        if (Application.isPlaying || !settingsRoot || panelLayoutVersion>=1) return;
        ResolveFonts();
        UpgradePanelLayout();
    }
    public RectTransform EditorNextArrow => nextDesktop;
    public void BuildSettingsPreview()
    {
        if (Application.isPlaying || settingsRoot) return;
        menu=GetComponent<JourneyMenuController>();
        ResolveFonts();
        CreateSettings();
        if (!settingsRoot) return;
        settingsRoot.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        UpgradePanelLayout();
        FitMap();
        draft=(Key[])Factory.Clone();
        pendingSensitivity=mouseSensitivity;
        pendingMode=FullScreenMode.FullScreenWindow;
        pendingSize=3;
        RefreshSettings();
        PaintMap();
        draft=null;
        authoredSettings=true;
    }
#endif
    private void Update()
    {
        if (!initialized) return;
        if (desktopApplied != Desktop) ApplyMode();
        if (!Desktop) return;
        var k = Keyboard.current;
        if (k!=null && pages && pages.IsOpen && !pages.Sliding && listening<0 &&
            Application.isFocused && !KeyboardFocused && !(wardrobe && wardrobe.IsOpen))
        {
            if (k.pageDownKey.wasPressedThisFrame) { pages.Next(); return; }
            if (k.pageUpKey.wasPressedThisFrame) { pages.Previous(); return; }
        }
        if (mapOpen || (pages && pages.Sliding && settingsRoot && settingsRoot.gameObject.activeSelf))
        {
            if (mapOpen && !pages.Sliding) EditKeys(k);
            return;
        }
        if (radial && radial.HeldByKey)
        {
            bool cancel=k==null || !Application.isFocused || paused || !menu.IsGameplayActive ||
                k.escapeKey.wasPressedThisFrame || Press(k,Bound(Key.Escape));
            if (!cancel && Mouse.current!=null)
                radial.MoveKeyboard(Mouse.current.delta.ReadValue()*mouseSensitivity);
            if (cancel || !Down(k,Bound(Key.Tab)))
            {
                wheelClosedFrame=Time.frameCount;
                radial.EndKeyboard(cancel);
            }
            SyncMouse();
            return;
        }
        if (k != null && Gameplay)
        {
            if (radial && Press(k,Bound(Key.Tab)))
            {
                ReleaseHeld();
                radial.BeginKeyboard();
                if (radial.HeldByKey) { SyncMouse(); return; }
            }
            if (Press(k,Bound(Key.H))) ToggleGuide();
        }
        SyncMouse();
        UpdateBoardAim();
        if (!Application.isFocused || k == null) { ReleaseHeld(); return; }
        if ((k.escapeKey.wasPressedThisFrame || Press(k,Bound(Key.Escape))) && !KeyboardFocused && !JourneyOpeningFilmSplit.IsPlaying)
        {
            ReleaseHeld();
            if (wardrobe && wardrobe.IsOpen) { wardrobe.Close(); return; }
            if (JourneyRadialMenu.IsOpen) { JourneyRadialMenu.DesktopBack(); return; }
            if (JourneyQuranReader.IsOpen) { JourneyQuranReader.DesktopBack(); return; }
            var yard = BusyYard;
            if (yard) { yard.DesktopBack(); return; }
            if (menu.IsFirstLanguageOpen || JourneyChestQuiz.IsBusy || JourneyPlayerCombat.IsRespawning) return;
            if (menu.IsSettingsOpen) menu.ShowMainMenu();
            else if (menu.HasStartedGame)
            {
                if (menu.IsMenuOpen) menu.HideMenusForGameplay();
                else if (!LightBrushPuzzle.IsMovementBlocked) menu.ShowMainMenu();
            }
            return;
        }
        if (!Gameplay) { ReleaseHeld(); return; }
        // Never send a gameplay Space to the last selected UI button.
        if (EventSystem.current && EventSystem.current.currentSelectedGameObject)
            EventSystem.current.SetSelectedGameObject(null);
        if (defenseHeld && (!Down(k,Bound(Key.Q)) || JourneyRideSession.IsOccupied || !combat || !combat.isActiveAndEnabled))
            ReleaseDefense();
        if (Press(k,Bound(Key.E)) && CanNavigate)
        {
            ReleaseHeld();
            Interact();
            return;
        }
        if (jump)
        {
            if (CanNavigate && !JourneyRideSession.IsOccupied)
                jump.ReadDesktopJump(Press(k,Bound(Key.Space)), Released(k,Bound(Key.Space)), Down(k,Bound(Key.Space)));
            else jump.CancelDesktopJump();
        }
        if (combat && combat.isActiveAndEnabled && !JourneyRideSession.IsOccupied)
        {
            if (CanNavigate && Press(k,Bound(Key.R)) && Available(combat.attackButton))
                combat.TryAttack();
            if (CanNavigate && Press(k,Bound(Key.Q)) && Available(combat.defendButton))
                defenseHeld = combat.BeginDefenseHold();
        }
    }

    private static bool Available(Button b) => b && b.isActiveAndEnabled && b.gameObject.activeInHierarchy && b.IsInteractable();
    private static bool Click(Button b)
    {
        if (!Available(b)) return false;
        b.onClick.Invoke(); return true;
    }
    private void Interact()
    {
        // Existing contextual buttons decide availability, speed and safety.
        if (JourneyRideSession.IsOccupied)
        {
            if (JourneyFlyingCarpet.IsRiding && carpet) carpet.CancelFlight();
            else if (car && car.IsDriving) car.Exit();
            else if (airWater && airWater.IsRiding) airWater.Exit();
            return;
        }
        if (Mouse.current != null)
        {
            Vector2 point = AimPoint;
            var selected = Hovered(point);
            if (selected)
            {
                // Never dispatch E to unrelated UI, shop buttons or quiz answers.
                var button = selected as Button;
                if (!button) return;
                if ((drone && button == drone.launchButton) || (carpet && button == carpet.boardButton))
                { Click(button); return; }
                TryYard(button);
                return;
            }
            foreach (var npc in oldMen) if (npc && npc.isActiveAndEnabled && npc.gameObject.scene == gameObject.scene && npc.TryDesktopInteract(point)) return;
            foreach (var npc in boys) if (npc && npc.isActiveAndEnabled && npc.gameObject.scene == gameObject.scene && npc.TryDesktopInteract(point)) return;
            foreach (var chest in chests) if (chest && chest.isActiveAndEnabled && chest.gameObject.scene == gameObject.scene && chest.TryDesktopInteract(point)) return;
        }
        if (TryYard(null)) return;
        if (car && car.TryDesktopEnter()) return;
        if (airWater && airWater.TryDesktopEnter()) return;
        if (carpet && Click(carpet.boardButton)) return;
        if (drone) Click(drone.launchButton);
    }
    private bool TryYard(Button button)
    {
        foreach (var yard in yards)
            if (yard && yard.gameObject.scene == gameObject.scene && yard.DesktopAction(button)) return true;
        return false;
    }
    private void ReleaseDefense()
    {
        if (defenseHeld && combat) combat.ReleaseDefenseHold();
        defenseHeld = false;
    }
    private void ReleaseHeld()
    {
        ReleaseDefense();
        if (jump) jump.CancelDesktopJump();
    }
    private void OnApplicationFocus(bool focus) { if (!focus) { ReleaseHeld(); if (desktopApplied) CaptureMouse(false); } }
    private void OnApplicationPause(bool value) { paused = value; if (paused) { ReleaseHeld(); if (desktopApplied) CaptureMouse(false); } }
    private void OnDisable()
    {
        if (instance != this) return;
        if (radial) radial.EndKeyboard(true);
        SetDesktopPage(false);
        if (boardDot) boardDot.gameObject.SetActive(false);
        if (desktopApplied) CaptureMouse(false);
        CloseMap();
        ReleaseHeld(); RestoreLayout();
        if (uiRoot) uiRoot.gameObject.SetActive(false);
        if (settingsRoot) settingsRoot.gameObject.SetActive(false);
        instance = null;
        if (!initialized) return;
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.PlatformInputChanged();
    }
    private void OnDestroy()
    {
        Canvas.preWillRenderCanvases-=SuppressTouchArt;
        if (boardDot) Destroy(boardDot.gameObject);
        if (uiRoot) Destroy(uiRoot.gameObject);
        if (!authoredSettings && settingsRoot) Destroy(settingsRoot.gameObject);
        foreach (var item in keyBadges) if (item.Value) Destroy(item.Value);
        keyBadges.Clear();
        if (roundBox) Destroy(roundBox);
        if (roundTexture) Destroy(roundTexture);
    }
    private void ApplyMode()
    {
        if (radial) radial.EndKeyboard(true);
        if (boardDot) boardDot.gameObject.SetActive(false);
        if (desktopApplied) CaptureMouse(false);
        CloseMap();
        ReleaseHeld(); RestoreLayout();
        desktopApplied = Desktop;
        if (desktopApplied)
        {
            // Do not let a broken optional settings reference interrupt the gameplay HUD.
            refreshAfterStart=true;
            ApplyHudCorner();
        }
        else SetDesktopPage(false);
        if (desktopApplied)
        {
            try { ApplyLayout(); }
            catch (Exception e) { Debug.LogException(e,this); }
            try { PrepareDesktopPage(); }
            catch (Exception e) { Debug.LogException(e,this); }
            if (!uiRoot) CreateHud();
        }
        if (uiRoot) uiRoot.gameObject.SetActive(false);
        lastLanguage=-1;
        RightScreenDragArea.ClearInput();
        JourneyMovementSettings.PlatformInputChanged();
    }

    private void ApplyHudCorner()
    {
        desktopButtons=FindRect("Player Buttons");
        desktopMap=FindRect("Journey Minimap");
        CacheTouchArt();
        SuppressTouchArt();
        Canvas.preWillRenderCanvases-=SuppressTouchArt;
        Canvas.preWillRenderCanvases+=SuppressTouchArt;
        HideTouch(desktopButtons);
        touchGroup=desktopButtons ? desktopButtons.GetComponent<CanvasGroup>() : null;
        if (desktopMap) Remember(desktopMap);
        KeepDesktopCorner();
    }
    private void KeepDesktopCorner()
    {
        if (touchGroup)
        {
            if (touchGroup.alpha!=0) touchGroup.alpha=0;
            if (touchGroup.blocksRaycasts) touchGroup.blocksRaycasts=false;
        }
        if (!desktopMap) return;
        var br=new Vector2(1,0);
        var pos=new Vector2(-22,22);
        if (desktopMap.anchorMin!=br) desktopMap.anchorMin=br;
        if (desktopMap.anchorMax!=br) desktopMap.anchorMax=br;
        if (desktopMap.pivot!=br) desktopMap.pivot=br;
        if (desktopMap.anchoredPosition!=pos) desktopMap.anchoredPosition=pos;
        if (!layouts.TryGetValue(desktopMap,out var original)) return;
        Vector3 scaled=original.scale*.88f;
        if (desktopMap.localScale!=scaled) desktopMap.localScale=scaled;
    }

    private void LateUpdate()
    {
        if (!initialized || !desktopApplied || !gameplayCanvas) return;
        bool playing=menu && menu.IsGameplayActive;
        if (refreshAfterStart || (playing && !gameplayWasActive))
        {
            refreshAfterStart=false;
            ApplyHudCorner();
            try { ApplyLayout(); }
            catch (Exception e) { Debug.LogException(e,this); }
        }
        gameplayWasActive=playing;
        KeepDesktopCorner();
        SyncMouse();
        bool visible=wiredSettings && pages && settingsRoot && settingsRoot.gameObject.activeInHierarchy && pages.IsOpen;
        if (visible)
        {
            FitMap();
            if (!mapOpen) OpenMap();
            if (mapOpen && mapLanguage!=JourneyLocalization.Language) PaintMap();
            if (!settingsWasVisible || lastSettingsLanguage!=JourneyLocalization.Language ||
                lastWidth!=Screen.width || lastHeight!=Screen.height || lastMode!=Screen.fullScreenMode)
                RefreshSettings();
        }
        else if (mapOpen) CloseMap();
        settingsWasVisible=visible;
        if (boardDot)
        {
            bool dotVisible = boardFrame == Time.frameCount && Looking;
            if (boardDot.gameObject.activeSelf != dotVisible) boardDot.gameObject.SetActive(dotVisible);
        }
        if (uiRoot && guide && timerLine) UpdateGuide();
    }
    private sealed class Layout
    {
        public Vector2 min, max, pivot, position, size;
        public Vector3 scale;
        public Layout(RectTransform r) { min = r.anchorMin; max = r.anchorMax; pivot = r.pivot; position = r.anchoredPosition; size = r.sizeDelta; scale = r.localScale; }
        public void Restore(RectTransform r)
        { r.anchorMin = min; r.anchorMax = max; r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition = position; r.localScale = scale; }
    }
    private RectTransform FindRect(string name) => gameplayCanvas.transform.Find(name) as RectTransform;
    private void Remember(RectTransform r) { if (r && !layouts.ContainsKey(r)) layouts.Add(r, new Layout(r)); }
    private void Place(RectTransform r, Vector2 anchor, Vector2 position, float scale)
    {
        if (!r) return;
        Remember(r); Layout original = layouts[r];
        r.anchorMin = r.anchorMax = anchor; r.anchoredPosition = position;
        r.localScale = original.scale * scale;
    }
    private void Badge(RectTransform target, string key)
    {
        if (!target) return;
        key = Legend(key);
        if (keyBadges.TryGetValue(target, out var existing) && existing)
        {
            var size = new Vector2(key.Length > 3 ? 95 : 54,35);
            ((RectTransform)existing.transform).sizeDelta=size;
            var text=existing.GetComponentInChildren<RTLTextMeshPro>(true);
            if(text) { text.rectTransform.sizeDelta=size; EnglishKey(text,key); }
            existing.SetActive(true);
            return;
        }
        // Non-interactive keyboard legend, parented to the existing clickable icon.
        var go = new GameObject("Desktop key " + key, typeof(RectTransform), typeof(Image));
        go.layer = target.gameObject.layer;
        var r = (RectTransform)go.transform; r.SetParent(target,false);
        r.anchorMin = r.anchorMax = new Vector2(.5f,0); r.pivot = new Vector2(.5f,1);
        r.sizeDelta = new Vector2(key.Length > 3 ? 95 : 54,35); r.anchoredPosition = new Vector2(0,5);
        var image = go.GetComponent<Image>(); image.color = new Color(.03f,.12f,.17f,.96f); image.raycastTarget = false;
        var label = Label(r, "Key", 26, r.sizeDelta, Vector2.zero);
        if (latinFont) label.font = latinFont;
        label.Farsi = false; label.ForceFix = false; label.text = key;
        keyBadges[target] = go;
    }
    // Keep Button.IsInteractable and the existing gameplay scripts alive.
    private readonly Dictionary<CanvasGroup,Vector2> hiddenTouch=new Dictionary<CanvasGroup,Vector2>();
    private void HideTouch(RectTransform button)
    {
        if (!button) return;
        var group=button.GetComponent<CanvasGroup>();
        if (!group) group=button.gameObject.AddComponent<CanvasGroup>();
        if (!hiddenTouch.ContainsKey(group))
            hiddenTouch.Add(group,new Vector2(group.alpha,group.blocksRaycasts?1:0));
        group.alpha=0;
        group.blocksRaycasts=false;
    }
    private void ApplyLayout()
    {
        Vector2 tr=new Vector2(1,1);
        foreach (var name in new[]{"GasButton","BrakeButton","NitroButton","ExitVehicleButton"})
            HideTouch(FindRect("DrivingPanel/"+name));
        foreach (var name in new[]{"Helicopter Buttons","Submarine Buttons"})
        {
            var panel=FindRect(name);
            if (!panel) continue;
            foreach (Transform item in panel)
            {
                string n=item.name.Trim();
                if(n=="Up" || n=="Down" || n.StartsWith("Nitro",StringComparison.Ordinal) ||
                    n.StartsWith("Exit",StringComparison.Ordinal) || n.StartsWith("Enter",StringComparison.Ordinal))
                    HideTouch(item as RectTransform);
            }
        }
        HideTouch(FindRect("EnterVehicleButton"));
        if (drone && drone.launchButton) HideTouch((RectTransform)drone.launchButton.transform);
        if (carpet && carpet.boardButton) Badge((RectTransform)carpet.boardButton.transform,"E");
        Place(FindRect("Coin And Score BG"), new Vector2(.5f,1), new Vector2(-100,-48), .80f);
        Place(FindRect("Gameplay Back"), tr, new Vector2(-48,-48), .72f);
        var health = FindRect("PlayerHealthUI");
        if (health)
        {
            Remember(health);
            var background = health.Find("HealthBackground") as RectTransform;
            if (background)
            {
                Vector3 offset = Vector3.Scale(background.localPosition, layouts[health].scale * .74f);
                Place(health, new Vector2(0,1), new Vector2(238,-55) - (Vector2)offset, .74f);
            }
        }
        foreach (var area in gameplayCanvas.GetComponentsInChildren<RightScreenDragArea>(true))
            foreach (var graphic in area.GetComponents<Graphic>())
            {
                if (!dragRaycasts.ContainsKey(graphic)) dragRaycasts.Add(graphic, graphic.raycastTarget);
                graphic.raycastTarget = false;
            }
        var toggle = FindRect("Setting Panel/Gameplay Musics Panel/Toggle");
        if (toggle)
        {
            if (!mobileOnly.ContainsKey(toggle.gameObject)) mobileOnly.Add(toggle.gameObject, toggle.gameObject.activeSelf);
            toggle.gameObject.SetActive(false);
        }
    }
    private void RestoreLayout()
    {
        Canvas.preWillRenderCanvases-=SuppressTouchArt;
        foreach(var pair in desktopArt) if(pair.Key) pair.Key.enabled=pair.Value;
        desktopArt.Clear();
        cachedChildren=-1;
        foreach(var pair in hiddenTouch)
            if(pair.Key) { pair.Key.alpha=pair.Value.x; pair.Key.blocksRaycasts=pair.Value.y>0; }
        hiddenTouch.Clear();
        foreach (var item in layouts) if (item.Key) item.Value.Restore(item.Key);
        layouts.Clear();
        foreach (var item in keyBadges) if (item.Value) item.Value.SetActive(false);
        foreach (var item in dragRaycasts) if (item.Key) item.Key.raycastTarget = item.Value;
        dragRaycasts.Clear();
        foreach (var item in mobileOnly) if (item.Key) item.Key.SetActive(item.Value);
        mobileOnly.Clear();
    }

    private RTLTextMeshPro Label(RectTransform parent, string name, float fontSize, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(RTLTextMeshPro));
        go.layer = parent.gameObject.layer;
        var r = (RectTransform)go.transform; r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = Vector2.zero; r.pivot = Vector2.zero; r.sizeDelta = size; r.anchoredPosition = pos;
        var t = go.GetComponent<RTLTextMeshPro>(); t.fontSize = fontSize; t.enableAutoSizing = true;
        t.fontSizeMin = 16; t.fontSizeMax = fontSize; t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1f,.94f,.80f); t.raycastTarget = false;
        return t;
    }
    private void Write(RTLTextMeshPro target, string value)
    {
        if (!target) return;
        if (fontSource)
        {
            var style = JourneyLocalization.Language == 1 ? fontSource.english : JourneyLocalization.Language == 2 ? fontSource.arabic : fontSource.persian;
            if (style != null && style.font) target.font = style.font;
        }
        if (JourneyLocalization.Language == 1 && latinFont) target.font = latinFont;
        JourneyLocalizedText.Write(target, value);
    }
    private const float HintDuration = 10f;
    private float hintStarted = -1f;
    private CanvasGroup guide;
    private RectTransform timerLine;
    private Sprite roundBox;
    private Texture2D roundTexture;
    private readonly RTLTextMeshPro[] keys = new RTLTextMeshPro[9], descriptions = new RTLTextMeshPro[9];
    private readonly RectTransform[] tiles = new RectTransform[9];
    private int lastContext = -1;
    private TMP_FontAsset latinFont, menuFont;

    // Reuse a small sliced sprite. No external sprite imports or scene edits.
    private Sprite RoundBox()
    {
        if (roundBox) return roundBox;
        const int n = 32;
        roundTexture = new Texture2D(n,n,TextureFormat.RGBA32,false) { name = "Keys / rounded mask",
            wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y=0; y<n; y++)
        for (int x=0; x<n; x++)
        {
            float dx = Mathf.Max(0,Mathf.Abs(x-15.5f)-4);
            float dy = Mathf.Max(0,Mathf.Abs(y-15.5f)-4);
            roundTexture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(12f-Mathf.Sqrt(dx*dx+dy*dy))));
        }
        roundTexture.Apply(false,true);
        roundBox = Sprite.Create(roundTexture,new Rect(0,0,n,n),Vector2.one*.5f,100,0,
            SpriteMeshType.FullRect,new Vector4(13,13,13,13));
        return roundBox;
    }
    private RectTransform Box(RectTransform parent,string id,float w,float h,float x,float y,Color color)
    {
        var go = new GameObject(id,typeof(RectTransform),typeof(Image));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent,false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.sizeDelta = new Vector2(w,h);
        rect.anchoredPosition = new Vector2(x,y);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        if (Application.isPlaying && h > 24) { image.sprite = RoundBox(); image.type = Image.Type.Sliced; }
        return rect;
    }
    private void CreateHud()
    {
        uiRoot = Box((RectTransform)gameplayCanvas.transform,"Desktop / Quick guide",1200,112,0,0,
            new Color(.022f,.085f,.12f,.94f));
        uiRoot.anchorMin = uiRoot.anchorMax = uiRoot.pivot = new Vector2(.5f,0);
        guide = uiRoot.gameObject.AddComponent<CanvasGroup>();
        guide.interactable = guide.blocksRaycasts = true;
        for (int i=0; i<tiles.Length; i++)
        {
            var tile = tiles[i] = Box(uiRoot,"Shortcut",138,82,0,17,new Color(.085f,.198f,.24f,.94f));
            var cap = Box(tile,"Keycap",104,34,17,41,new Color(1f,.82f,.44f));
            keys[i] = Label(cap,"Key",22,cap.sizeDelta,Vector2.zero);
            keys[i].color = new Color(.037f,.111f,.143f);
            keys[i].fontSizeMin = 11;
            keys[i].fontStyle = FontStyles.Bold;
            descriptions[i] = Label(tile,"Action",24,new Vector2(130,38),new Vector2(4,1));
            descriptions[i].color = new Color(.96f,1f,.99f);
        }
        tiles[8].name="Toggle guide";
        Clickable(tiles[8],ToggleGuide);
        timerLine = Box(uiRoot,"Time left",1,3,16,7,new Color(.29f,.93f,.81f));
        uiRoot.gameObject.SetActive(false);
    }
    private void Shortcut(int index,string key,string fa,string en,string ar)
    {
        // ASCII shortcuts and shaped captions never share a bidi run.
        key = Legend(key);
        var cap = keys[index];
        if (key == "Mouse" && lastLanguage != 1)
            Caption(cap, lastLanguage == 0 ? "ماوس" : "الفأرة");
        else
        {
            if (latinFont) cap.font = latinFont;
            cap.Farsi = false;
            cap.ForceFix = false;
            cap.text = key;
        }
        Caption(descriptions[index],JourneyLocalization.Choose(fa,en,ar));
    }

    private void Caption(RTLTextMeshPro text,string value)
    {
        Write(text,value);
        int language=JourneyLocalization.Language;
        text.Farsi = language == 0;
        text.ForceFix = language != 1;
        text.UpdateText();
        if (language != 1 && menuFont && menuFont != text.font)
        {
            // Check the actual shaped presentation forms, not the source Unicode alone.
            string shaped = text.text;
            if (Missing(menuFont, shaped) < Missing(text.font, shaped)) text.font = menuFont;
        }
    }
    private static int Missing(TMP_FontAsset font,string text)
    {
        if (!font) return int.MaxValue;
        int count = 0;
        foreach (char c in text)
            if (!char.IsWhiteSpace(c) && c != '\u200c' && !font.HasCharacter((int)c)) count++;
        return count;
    }
    private void PopulateGuide(int context)
    {
        int count = 0;
        if (context == 1)
        {
            Shortcut(count++,"W / S","گاز و ترمز","Gas / brake","تسارع وفرامل");
            Shortcut(count++,"A / D","فرمان","Steer","توجيه");
            Shortcut(count++,"Shift","نیترو","Boost","تسريع");
        }
        else if (context != 3)
            Shortcut(count++,"WASD","حرکت","Move","حركة");
        if (context != 4) Shortcut(count++,"Mouse","دوربین","Camera","الكاميرا");
        if (context == 0 || context == 5)
        {
            Shortcut(count++,"Space","پرش","Jump","قفز");
            Shortcut(count++,"E","تعامل","Interact","تفاعل");
            if (context==5) Shortcut(count++,"LMB","شلیک","Fire","إطلاق");
            else Shortcut(count++,"R","حمله","Attack","هجوم");
            Shortcut(count++,"Q","دفاع","Defend","دفاع");
        }
        else if (context == 2)
        {
            Shortcut(count++,"Space","بالا رفتن","Ascend","صعود");
            Shortcut(count++,"Ctrl","پایین رفتن","Descend","نزول");
            if (guideRide && guideRide.kind == JourneyAirWaterVehicle.VehicleKind.Submarine)
                Shortcut(count++,"Shift","نیترو","Boost","تسريع");
        }
        if (context == 1 || context == 2) Shortcut(count++,"E","خروج","Exit","خروج");
        if (context == 3) Shortcut(count++,"E","لغو پرواز","End flight","إلغاء الرحلة");
        if (context==0 || context==5) Shortcut(count++,"Tab","منوی شعاعی","Radial Menu","القائمة الدائرية");
        Shortcut(count++,"Esc","منو","Menu","القائمة");
        // Slot 8 always owns the same button, even in vehicles with fewer commands.
        Shortcut(8,"H","بستن راهنما","Hide guide","إخفاء الدليل");
        for (int i=0; i<tiles.Length; i++)
        {
            bool show=i<count || i==8;
            tiles[i].gameObject.SetActive(show);
            if (!show) continue;
            int slot=i==8 ? count : i;
            tiles[i].anchoredPosition=new Vector2(15+146*(lastLanguage==1 ? slot : count-slot),17);
        }
        uiRoot.sizeDelta = new Vector2(22+146*(count+1),112);
    }
    private JourneyAirWaterVehicle guideRide;
    private Help previousHelp;
    private float previousStart;

    private void UpdateGuide()
    {
        // Detect boarding even when the initial on-foot hint has already expired.
        var ride = airWater && airWater.IsRiding ? airWater.Current : null;
        if (!object.ReferenceEquals(ride, guideRide))
        {
            if (ride)
            {
                if (object.ReferenceEquals(guideRide, null))
                {
                    previousHelp = helpMode;
                    previousStart = hintStarted;
                }
                hintStarted = Time.unscaledTime;
                helpMode = Help.Timed;
            }
            else
            {
                helpMode = previousHelp;
                hintStarted = previousStart;
            }
            guideRide = ride;
            lastContext = -1;
        }
        if (hintStarted < 0 && Gameplay) hintStarted = Time.unscaledTime;
        float age = Time.unscaledTime - hintStarted;
        if (!GuideVisible || !Gameplay)
        {
            if (uiRoot.gameObject.activeSelf) uiRoot.gameObject.SetActive(false);
            return;
        }
        int context = car && car.IsDriving ? 1 : airWater && airWater.IsRiding ? 2 :
            JourneyFlyingCarpet.IsRiding ? 3 : drone && drone.IsFlying ? 4 : WeaponAim ? 5 : 0;
        int language = JourneyLocalization.Language;
        if (lastContext != context || lastLanguage != language)
        {
            lastContext = context; lastLanguage = language;
            PopulateGuide(context);
        }
        float width = uiRoot.sizeDelta.x;
        float room = ((RectTransform)gameplayCanvas.transform).rect.width - 100;
        uiRoot.localScale = Vector3.one * Mathf.Clamp(room/width,.35f,1f);
        bool pinned = helpMode==Help.Pinned;
        float alpha = pinned ? 1f : Mathf.SmoothStep(0,1,Mathf.Min(age/.25f,(HintDuration-age)/.65f));
        guide.alpha = alpha;
        uiRoot.anchoredPosition = new Vector2(0,12+12*alpha);
        timerLine.sizeDelta = new Vector2((width-32)*(pinned?1f:1-age/HintDuration),3);
        if (!uiRoot.gameObject.activeSelf) uiRoot.gameObject.SetActive(true);
    }
    private void CreateSettings()
    {
        pages=menu.GetComponent<JourneySettingsPages>();
        if (!pages || !pages.secondPage || (!Application.isPlaying && !pages.rightArrow) || !pages.leftArrow || !pages.secondBackButton)
        {
            Debug.LogError("Missing JourneySettingsPages navigation.",this);
            return;
        }
        var template=pages.secondPage;
        var graphic=template.Find("Graphic Panel");
        var cameraBoard=template.Find("Camera Panel");
        var keyTemplate=graphic ? graphic.Find("High Quality") : null;
        if (!cameraBoard || !keyTemplate || !keyTemplate.TryGetComponent(out keySkin))
        {
            Debug.LogError("Desktop settings needs the original Graphic Panel and Camera Panel.",this);
            return;
        }
        settingsRoot=Skin((RectTransform)template.parent,"Setting Panel (3)",template.GetComponent<Image>(),0,0,0,0);
        settingsRoot.anchorMin=Vector2.zero;settingsRoot.anchorMax=Vector2.one;
        settingsRoot.gameObject.SetActive(false);
        settingsRoot.GetComponent<Image>().raycastTarget=true;
        settingsRoot.gameObject.AddComponent<CanvasGroup>();
        if (!Application.isPlaying) nextDesktop=Arrow(template,pages.rightArrow,"Right Arrow");
        previousDesktop=Arrow(settingsRoot,pages.leftArrow,"Left Arrow");
        backDesktop=Arrow(settingsRoot,pages.secondBackButton,"Back");
        fitRoot=Box(settingsRoot,"Screen fit",1760,1050,0,0,Color.clear);
        fitRoot.anchorMin=fitRoot.anchorMax=fitRoot.pivot=Vector2.one*.5f;
        mapPanel=Box(fitRoot,"Keyboard and display",1760,1050,0,0,Color.clear);
        mapPanel.anchorMin=mapPanel.anchorMax=mapPanel.pivot=Vector2.one*.5f;
        var left=Skin(mapPanel,"Movement",graphic.GetComponent<Image>(),579,922,0,128);
        var middle=Skin(mapPanel,"Actions",cameraBoard.GetComponent<Image>(),579,922,590,128);
        var display=Skin(mapPanel,"Display",graphic.GetComponent<Image>(),579,922,1180,128);
        CreateMap(left,middle);
        settingsTitle=Heading(display);
        resolutionText=Label(display,"Current resolution",30,new Vector2(420,55),new Vector2(80,678));
        resolutionButtons=new Image[resolutions.Length];
        for (int i=0;i<resolutions.Length;i++)
        {
            var value=resolutions[i];
            string name=value.x+" × "+value.y;
            var button=PaperButton(display,name,56+236*(i%2),577-101*(i/2),231,98);
            button.fontSizeMin=17;
            EnglishKey(button,name+(i==3?"\nFull HD":i==4?"\n2K / QHD":i==5?"\n4K / UHD":""));
            resolutionButtons[i]=button.transform.parent.GetComponent<Image>();
        }
        sensitivityText=PaperButton(display,"Mouse sensitivity",55,251,470,105);
        fullscreenText=PaperButton(display,"Fullscreen",55,133,470,105);
    }
    private void PrepareDesktopPage()
    {
        if (!pages) pages=GetComponent<JourneySettingsPages>();
        if (!pages || !pages.secondPage)
        {
            Debug.LogError("Journey: missing JourneySettingsPages or Setting Panel (2).",this);
            return;
        }
        if (!settingsRoot) wiredSettings=false;
        if (!wiredSettings)
        {
            if (!settingsRoot)
            {
                settingsRoot=FindRect("Setting Panel (3)");
                if (settingsRoot) authoredSettings=true;
            }
            bool restored=false;
            if (settingsRoot)
            {
                try
                {
                    RepairPageLinks();
                    UpgradePanelLayout();
                    WireSettings();
                    restored=true;
                }
                catch (Exception error)
                {
                    Debug.LogWarning("Journey: using a temporary desktop settings page. Saved scene unchanged. "+error.Message,this);
                    settingsRoot.gameObject.SetActive(false);
                    if(nextDesktop) nextDesktop.gameObject.SetActive(false);
                }
            }
            if (!restored)
            {
                // Runtime objects only. Never delete or overwrite an edited page in the scene.
                authoredSettings=false;
                panelLayoutVersion=0;
                settingsRoot=null;
                nextDesktop=null;
                rowNames=new RTLTextMeshPro[Factory.Length];
                rowKeys=new RTLTextMeshPro[Factory.Length];
                rowCaps=new Image[Factory.Length];
                CreateSettings();
                if (!settingsRoot) return;
                UpgradePanelLayout();
                WireSettings();
            }
        }
        SetDesktopPage(true);
    }

    private static T Resolve<T>(T saved,Transform parent,string path) where T:Component
    {
        if (saved) return saved;
        var child=parent.Find(path);
        if (child && child.TryGetComponent<T>(out var value)) return value;
        throw new InvalidOperationException("Missing "+parent.name+"/"+path);
    }
    private static T[] Sized<T>(T[] array,int count)
    {
        if (array==null || array.Length!=count) Array.Resize(ref array,count);
        return array;
    }
    private static Button ActionButton(Component label)
    {
        var button=label.GetComponentInParent<Button>(true);
        if (!button) throw new InvalidOperationException("Button missing for "+label.name);
        return button;
    }
    private void RepairPageLinks()
    {
        var second=pages.secondPage;
        settingsRoot.gameObject.SetActive(false);
        if (!nextDesktop) nextDesktop=second.Find("Right Arrow") as RectTransform;
        if (nextDesktop) nextDesktop.gameObject.SetActive(false);
        previousDesktop=Resolve(previousDesktop,settingsRoot,"Left Arrow");
        backDesktop=Resolve(backDesktop,settingsRoot,"Back");
        fitRoot=Resolve(fitRoot,settingsRoot,"Screen fit");
        mapPanel=Resolve(mapPanel,fitRoot,"Keyboard and display");
        mapTitle=Resolve(mapTitle,mapPanel,"Movement/Heading");
        secondTitle=Resolve(secondTitle,mapPanel,"Actions/Heading");
        mapHint=Resolve(mapHint,mapPanel,"Hint");
        resetText=Resolve(resetText,mapPanel,"Defaults/Label");
        cancelText=Resolve(cancelText,mapPanel,"Cancel/Label");
        saveText=Resolve(saveText,mapPanel,"Save/Label");
        settingsTitle=Resolve(settingsTitle,mapPanel,"Display/Heading");
        resolutionText=Resolve(resolutionText,mapPanel,"Display/Current resolution");
        sensitivityText=Resolve(sensitivityText,mapPanel,"Display/Mouse sensitivity/Label");
        fullscreenText=Resolve(fullscreenText,mapPanel,"Display/Fullscreen/Label");
        rowNames=Sized(rowNames,Factory.Length);
        rowKeys=Sized(rowKeys,Factory.Length);
        rowCaps=Sized(rowCaps,Factory.Length);
        for(int i=0;i<Factory.Length;i++)
        {
            string row=(i<7?"Movement/Binding ":"Actions/Binding ")+i;
            rowNames[i]=Resolve(rowNames[i],mapPanel,row+"/Action");
            rowCaps[i]=Resolve(rowCaps[i],mapPanel,row+"/Keycap");
            rowKeys[i]=Resolve(rowKeys[i],mapPanel,row+"/Keycap/Key");
            ActionButton(rowNames[i]);
        }
        resolutionButtons=Sized(resolutionButtons,resolutions.Length);
        for(int i=0;i<resolutions.Length;i++)
        {
            var size=resolutions[i];
            resolutionButtons[i]=Resolve(resolutionButtons[i],mapPanel,"Display/"+size.x+" × "+size.y);
            ActionButton(resolutionButtons[i]);
        }
        ActionButton(resetText); ActionButton(cancelText); ActionButton(saveText);
        ActionButton(sensitivityText); ActionButton(fullscreenText);
        if (!previousDesktop.GetComponent<Button>() || !backDesktop.GetComponent<Button>())
            throw new InvalidOperationException("Missing settings navigation components.");
        fitRoot.gameObject.SetActive(true);
        mapPanel.gameObject.SetActive(true);
    }

    private void WireSettings()
    {
        if (wiredSettings || !settingsRoot) return;
        baseCap=Array.ConvertAll(rowCaps,image=>image.color);
        baseKey=Array.ConvertAll(rowKeys,label=>label.color);
        baseResolution=Array.ConvertAll(resolutionButtons,image=>image.color);
        previousDesktop.GetComponent<Button>().onClick.AddListener(LeavePage);
        backDesktop.GetComponent<Button>().onClick.AddListener(()=>{ CloseMap();menu.ShowMainMenu(); });
        resetText.GetComponentInParent<Button>(true).onClick.AddListener(ResetMap);
        cancelText.GetComponentInParent<Button>(true).onClick.AddListener(LeavePage);
        saveText.GetComponentInParent<Button>(true).onClick.AddListener(SaveMap);
        for (int i=0;i<rowNames.Length;i++)
        {
            int slot=i;
            rowNames[i].GetComponentInParent<Button>(true).onClick.AddListener(()=>Listen(slot));
        }
        for (int i=0;i<resolutionButtons.Length;i++)
        {
            int index=i;
            resolutionButtons[i].GetComponent<Button>().onClick.AddListener(()=>ChooseResolution(index));
        }
        sensitivityText.GetComponentInParent<Button>(true).onClick.AddListener(()=>
        {
            pendingSensitivity=pendingSensitivity>=1.99f ? .5f : Mathf.Min(2f,pendingSensitivity+.25f);
            RefreshSettings();
        });
        fullscreenText.GetComponentInParent<Button>(true).onClick.AddListener(()=>
        {
            pendingMode=pendingMode==FullScreenMode.Windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            RefreshSettings();
        });
        wiredSettings=true;
    }
    private float pendingSensitivity;
    private FullScreenMode pendingMode;
    private int pendingSize=-1;
    private void ChooseResolution(int index)
    {
        pendingSize=index;
        RefreshSettings();
    }
    private bool settingsWasVisible;
    private int lastWidth, lastHeight;
    private FullScreenMode lastMode;
    private void RefreshSettings()
    {
        lastSettingsLanguage = JourneyLocalization.Language;

        lastWidth = Screen.width; lastHeight = Screen.height; lastMode = Screen.fullScreenMode;
        Write(settingsTitle,JourneyLocalization.Choose("تنظیمات ویندوز","Desktop settings","إعدادات ويندوز"));
        Write(sensitivityText,JourneyLocalization.Choose("حساسیت ماوس","Mouse sensitivity","حساسية الفأرة") + ": " + pendingSensitivity.ToString("0.00"));
        var size=pendingSize>=0 ? resolutions[pendingSize] : new Vector2Int(Screen.width,Screen.height);
        EnglishKey(resolutionText,size.x+" × "+size.y);
        for(int i=0;i<resolutions.Length;i++)
        {
            bool selected=size==resolutions[i];
            if (baseResolution!=null)
                resolutionButtons[i].color=selected ? new Color(.55f,1f,.65f) : baseResolution[i];
        }
        Write(fullscreenText,pendingMode == FullScreenMode.Windowed ? JourneyLocalization.Choose("حالت پنجره","Windowed","وضع النافذة") : JourneyLocalization.Choose("تمام صفحه","Fullscreen","ملء الشاشة"));
    }
}
