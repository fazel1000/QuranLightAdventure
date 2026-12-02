using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class JourneyChestQuiz : MonoBehaviour
{
    public Animator chestAnimator;
    public GameObject lightFx;
    public float interactionDistance = 5f;
    public JourneyMenuController menu;
    public Transform player;
    public Camera interactionCamera;
    public GameObject questionPanel;
    public TMP_Text questionText, progressText, scoreText;
    public Button[] answerButtons = new Button[4];
    private int question, score;
    private ParticleSystem[] chestParticles;
    private bool opened, showing;
    public float questionDelay = 1.35f;

    void Awake() { if (!chestAnimator) chestAnimator = GetComponentInChildren<Animator>(); if (!interactionCamera) interactionCamera=Camera.main; if (!menu) menu = FindFirstObjectByType<JourneyMenuController>(FindObjectsInactive.Include); if (!player) foreach (var c in FindObjectsByType<GameCreator.Runtime.Characters.Character>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (c.IsPlayer) { player = c.transform; break; } if (questionPanel) questionPanel.SetActive(false); if (lightFx) lightFx.SetActive(false); chestParticles = GetComponentsInChildren<ParticleSystem>(true); foreach (var particle in chestParticles) particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); if (chestAnimator) { chestAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate; chestAnimator.Play("Idle", 0, 0f); chestAnimator.Update(0f); chestAnimator.enabled = false; } }
    void Update() { if (opened || !player || (menu && !menu.IsGameplayActive) || Vector3.Distance(player.position, transform.position) > interactionDistance) return; if ((Input.GetMouseButtonDown(0) || Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) && HitChest()) StartCoroutine(Open()); }
    bool HitChest(){if(!interactionCamera) interactionCamera=Camera.main;if(!interactionCamera)return false;Vector2 p=Input.touchCount>0?Input.GetTouch(0).position:(Vector2)Input.mousePosition;var ray=interactionCamera.ScreenPointToRay(p);return Physics.Raycast(ray,out var hit,100f,~0,QueryTriggerInteraction.Collide)&&(hit.transform==transform||hit.transform.IsChildOf(transform));}
    System.Collections.IEnumerator Open() { opened = true; if (chestAnimator) { chestAnimator.enabled = true; chestAnimator.CrossFadeInFixedTime("Opening_UnCommon", .1f); } foreach (var particle in chestParticles) particle.Play(true); yield return new WaitForSeconds(questionDelay); if (lightFx) lightFx.SetActive(true); EnsureUI(); questionPanel.SetActive(true); showing = true; Show(); }
    public void Answer(int selected) { if (!showing) return; if (selected == Correct(question)) score++; question++; if (question >= 10) { questionText.text = JourneyLocalization.Choose("آزمون تمام شد", "Quiz complete", "اكتمل الاختبار"); scoreText.text = JourneyLocalization.Choose("امتیاز نهایی: "+score+" از ۱۰", "Final score: "+score+" / 10", "النتيجة: "+score+" / 10"); foreach (var b in answerButtons) if (b) b.gameObject.SetActive(false); StartCoroutine(HidePanel()); } else Show(); }
    System.Collections.IEnumerator HidePanel() { yield return new WaitForSeconds(2f); var cg=questionPanel.GetComponent<CanvasGroup>() ?? questionPanel.AddComponent<CanvasGroup>(); for(float t=0;t<.3f;t+=Time.unscaledDeltaTime){cg.alpha=1f-t/.3f;yield return null;} questionPanel.SetActive(false); showing=false; }
    static readonly string[] Fa={"اولین سوره قرآن کدام است؟","قرآن چند جزء دارد؟","آخرین سوره قرآن کدام است؟","سوره حمد چند آیه دارد؟","کدام سوره قلب قرآن نام دارد؟","قرآن بر کدام پیامبر نازل شد؟","سوره اخلاص درباره چیست؟","کدام سوره با الحمدلله آغاز می‌شود؟","سوره فلق چند آیه دارد؟","نمازهای واجب روزانه چند تا هستند؟"};
    static readonly string[] En={"Which is the first surah?","How many Juz are in the Quran?","Which is the last surah?","How many verses are in Al-Fatihah?","Which surah is called the heart of Quran?","To which prophet was Quran revealed?","What is Al-Ikhlas about?","Which surah begins with Alhamdulillah?","How many verses are in Al-Falaq?","How many obligatory prayers are daily?"};
    static readonly string[] Ar={"ما أول سورة؟","كم جزءًا في القرآن؟","ما آخر سورة؟","كم آية في الفاتحة؟","أي سورة تسمى قلب القرآن؟","على أي نبي نزل القرآن؟","عم تتحدث سورة الإخلاص؟","أي سورة تبدأ بالحمد لله؟","كم آية في الفلق؟","كم صلاة مفروضة يوميًا؟"};
    static readonly string[][] Options={new[]{"حمد|ناس|فلق|اخلاص","20|25|30|40","ناس|فلق|حمد|کوثر","5|6|7|8","یس|ملک|رحمن|نبأ","موسی|عیسی|محمد|نوح","توحید|نماز|روزه|حج","حمد|ناس|کوثر|فلق","3|4|5|6","3|4|5|6"}};
    void Show() { int l=JourneyLocalization.Language; questionText.text=(l==1?En:l==2?Ar:Fa)[question]; progressText.text=(question+1)+" / 10"; scoreText.text=JourneyLocalization.Choose("امتیاز: "+score,"Score: "+score,"النتيجة: "+score); var a=Options[0][question].Split('|'); for(int i=0;i<4;i++){var t=answerButtons[i].GetComponentInChildren<TMP_Text>();if(t)t.text=a[i];} }
    int Correct(int i) { return i % 4; }
    void EnsureUI()
    {
        if (questionPanel) return;
        var canvas = new GameObject("Chest Quiz Canvas").AddComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=500; canvas.gameObject.AddComponent<GraphicRaycaster>(); canvas.gameObject.AddComponent<CanvasScaler>();
        questionPanel=new GameObject("Chest Quiz Panel"); questionPanel.transform.SetParent(canvas.transform,false); var r=questionPanel.AddComponent<RectTransform>(); r.anchorMin=new Vector2(.15f,.12f); r.anchorMax=new Vector2(.85f,.88f); r.offsetMin=r.offsetMax=Vector2.zero; var bg=questionPanel.AddComponent<Image>(); bg.color=new Color(.03f,.06f,.12f,.96f); var layout=questionPanel.AddComponent<VerticalLayoutGroup>(); layout.padding=new RectOffset(25,25,25,25); layout.spacing=10;
        questionText=Text("Question",28); progressText=Text("Progress",20); scoreText=Text("Score",20); answerButtons=new Button[4]; for(int i=0;i<4;i++){ int n=i; var go=new GameObject("Answer "+i); go.transform.SetParent(questionPanel.transform,false); var image=go.AddComponent<Image>(); image.color=new Color(.12f,.25f,.42f,1); var b=go.AddComponent<Button>(); b.targetGraphic=image; b.onClick.AddListener(()=>Answer(n)); answerButtons[i]=b; var t=Text("Answer Text",20); t.transform.SetParent(go.transform,false); var tr=t.GetComponent<RectTransform>(); tr.anchorMin=Vector2.zero; tr.anchorMax=Vector2.one; tr.offsetMin=tr.offsetMax=Vector2.zero; }
    }
    TMP_Text Text(string name,int size){var go=new GameObject(name);go.transform.SetParent(questionPanel.transform,false);var t=go.AddComponent<TextMeshProUGUI>();t.fontSize=size;t.color=Color.white;t.alignment=TextAlignmentOptions.Center;t.enableWordWrapping=true;return t;}
}
