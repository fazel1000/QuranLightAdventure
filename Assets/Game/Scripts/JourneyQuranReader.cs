using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class JourneyQuranReader : MonoBehaviour
{
    [Serializable] private struct Chapter { public int number, verses, dataOffset; public string title; }
    [Serializable] private struct Card
    {
        public Button button;
        public TMP_Text text, percent, status;
        public Image stars;
    }

    [SerializeField] private float degreesPerSecond = 15f;
    [SerializeField] private GameObject panel, chapterPage, versePage;
    [SerializeField] private Button back, previous, next;
    [SerializeField] private TMP_Text title;
    [SerializeField] private Card[] chapters, verses;
    [SerializeField] private Chapter[] catalog;
    [SerializeField] private Sprite[] starsByCount = new Sprite[6];
    [SerializeField] private QuranJsonRepository repository;
    [SerializeField] private JourneyVerseVoicePanel voice;
    private readonly Dictionary<int, float> scores = new Dictionary<int, float>();
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private int chapter = -1, page, chapterListPage, selected = -1;

    private void Awake()
    {
        back.onClick.AddListener(Back);
        previous.onClick.AddListener(() => Move(-1));
        next.onClick.AddListener(() => Move(1));
        for (int i = 0; i < chapters.Length; i++)
        {
            int slot = i;
            chapters[i].button.onClick.AddListener(() => OpenChapter(slot));
        }
        for (int i = 0; i < verses.Length; i++)
        {
            int slot = i;
            verses[i].button.onClick.AddListener(() => Record(slot));
        }
    }

    private void OnEnable() => voice.ScoreEvaluated += Scored;
    private void OnDisable()
    {
        voice.ScoreEvaluated -= Scored;
        if (panel.activeSelf) Close();
    }

    private void Update()
    {
        transform.Rotate(Vector3.up, degreesPerSecond * Time.deltaTime, Space.World);
        if (panel.activeSelf || JourneyChestQuiz.IsBusy || JourneyRadialMenu.IsOpen) return;
        Vector2 point;
        if (Input.touchCount > 0)
        {
            Touch touch = Input.GetTouch(0);
            if (touch.phase != TouchPhase.Began) return;
            point = touch.position;
        }
        else
        {
            if (!Input.GetMouseButtonDown(0)) return;
            point = Input.mousePosition;
        }
        Camera cam = Camera.main;
        if (!cam || !Physics.Raycast(cam.ScreenPointToRay(point), out var hit) || hit.transform != transform) return;
        if (EventSystem.current)
        {
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            foreach (var ui in hits)
                if (ui.module is GraphicRaycaster && ui.gameObject.GetComponentInParent<Selectable>()) return;
        }
        if (!voice.OpenReader()) return;
        chapter = -1;
        page = 0;
        panel.SetActive(true);
        Render();
    }

    private void Close()
    {
        voice.CloseReader();
        panel.SetActive(false);
        selected = -1;
    }

    private void Back()
    {
        if (chapter < 0) { Close(); return; }
        voice.ReleaseReaderVerse();
        chapter = -1;
        page = chapterListPage;
        Render();
    }

    private void OpenChapter(int slot)
    {
        chapterListPage = page;
        chapter = page * chapters.Length + slot;
        page = 0;
        Render();
    }

    private void Move(int delta)
    {
        if (chapter >= 0) voice.ReleaseReaderVerse();
        page += delta;
        Render();
    }

    private int VerseNumber(int slot) => page * verses.Length + slot + 1;
    private int ScoreKey(int slot) => catalog[chapter].number * 1000 + VerseNumber(slot);

    private void Render()
    {
        selected = -1;
        bool list = chapter < 0;
        chapterPage.SetActive(list);
        versePage.SetActive(!list);
        Card[] cards = list ? chapters : verses;
        int count = list ? catalog.Length : catalog[chapter].verses;
        int start = page * cards.Length;
        previous.interactable = page > 0;
        next.interactable = start + cards.Length < count;
        JourneyLocalizedText.Write(title, list ? "سوره‌ها" : catalog[chapter].title, !list);
        for (int i = 0; i < cards.Length; i++)
        {
            Card card = cards[i];
            card.button.gameObject.SetActive(start + i < count);
            if (start + i >= count) continue;
            if (list) { JourneyLocalizedText.Write(card.text, catalog[start + i].title, true); continue; }
            Chapter current = catalog[chapter];
            int number = VerseNumber(i);
            JourneyLocalizedText.Write(card.text, number + "  " + repository.GetVerseDisplayText(current.number, number + current.dataOffset), true);
            JourneyLocalizedText.Write(card.status, "برای تلاوت بزن");
            card.percent.text = "—";
            bool graded = scores.TryGetValue(ScoreKey(i), out float score);
            if (graded) JourneyLocalization.WritePercent(card.percent, score);
            SetStars(card, graded ? score : 0f);
        }
    }

    private void SetStars(Card card, float score)
    {
        int count = Mathf.Clamp(Mathf.RoundToInt(score / 20f), 0, 5);
        card.stars.sprite = count < starsByCount.Length ? starsByCount[count] : null;
        card.stars.enabled = card.stars.sprite != null;
    }

    private void Record(int slot)
    {
        if (voice.IsRecordPending || voice.IsAssessing || (voice.IsRecording && selected != slot)) return;
        selected = slot;
        Chapter current = catalog[chapter];
        voice.RecordReaderVerse(current.number, VerseNumber(slot) + current.dataOffset, verses[slot].percent, verses[slot].status);
    }

    private void Scored(float score)
    {
        if (!panel.activeSelf || selected < 0) return;
        scores[ScoreKey(selected)] = score;
        SetStars(verses[selected], score);
    }
}
