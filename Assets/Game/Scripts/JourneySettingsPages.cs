using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent, DefaultExecutionOrder(900)]
public sealed class JourneySettingsPages : MonoBehaviour
{
    public RectTransform firstPage, secondPage;
    public Button rightArrow, leftArrow, secondBackButton;
    public JourneyMenuController menu;
    [Min(0.05f)] public float slideSeconds = 0.35f;
    public int CurrentPage { get; private set; }
    public bool IsOpen { get; private set; }
    private Vector2 firstPosition, secondPosition;
    private bool captured;
    private Coroutine sliding;
    private CanvasGroup firstGroup, secondGroup;
    private bool firstInteractable, firstBlocks, secondInteractable, secondBlocks;
    private void Awake() { Capture(); if (secondPage != null) secondPage.gameObject.SetActive(false); }
    private void OnEnable()
    {
        if (rightArrow != null) rightArrow.onClick.AddListener(Next);
        if (leftArrow != null) leftArrow.onClick.AddListener(Previous);
        if (secondBackButton != null) secondBackButton.onClick.AddListener(Back);
    }
    private void OnDisable()
    {
        if (rightArrow != null) rightArrow.onClick.RemoveListener(Next);
        if (leftArrow != null) leftArrow.onClick.RemoveListener(Previous);
        if (secondBackButton != null) secondBackButton.onClick.RemoveListener(Back);
        HideAll();
    }
    private void Capture()
    {
        if (captured || firstPage == null || secondPage == null) return;
        firstPosition = firstPage.anchoredPosition; secondPosition = secondPage.anchoredPosition;
        firstGroup = firstPage.GetComponent<CanvasGroup>() ?? firstPage.gameObject.AddComponent<CanvasGroup>();
        secondGroup = secondPage.GetComponent<CanvasGroup>() ?? secondPage.gameObject.AddComponent<CanvasGroup>();
        captured = true;
    }
    private RectTransform thirdPage;
    private Button forwardToDesktop;

    private void OpenDesktopPage()
    {
        if (!JourneyPlatformControls.IsDesktop || !IsOpen || Sliding || CurrentPage!=1) return;
        if (!thirdPage)
        {
            var controls=GetComponent<JourneyPlatformControls>();
            if (controls) controls.EnsureDesktopSettings();
        }
        if (thirdPage) BeginSlide(2);
        else Debug.LogError("Journey: Setting Panel (3) is not registered. Check the desktop controls on MenuManager.",this);
    }

    // The scene arrow is the runtime button as well as the editor preview.
    private void RefreshForwardArrow()
    {
        if (!secondPage) return;
        bool show = JourneyPlatformControls.IsDesktop && IsOpen && CurrentPage == 1;
        if (!forwardToDesktop)
        {
            var rect = secondPage.Find("Right Arrow") as RectTransform;
            if (!rect && !show) return;
            bool generated = !rect;
            if (generated)
            {
                var go = new GameObject("Right Arrow", typeof(RectTransform), typeof(Image), typeof(Button));
                go.layer = secondPage.gameObject.layer;
                rect = (RectTransform)go.transform;
                rect.SetParent(secondPage, false);
                rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
                rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(100, 100);
                rect.anchoredPosition = new Vector2(-95, 0);
            }
            var image = rect.GetComponent<Image>();
            if (!image) image = rect.gameObject.AddComponent<Image>();
            if (!image.sprite)
            {
                if (rightArrow && rightArrow.image && rightArrow.image.sprite)
                    image.sprite = rightArrow.image.sprite;
                else if (leftArrow && leftArrow.image)
                {
                    image.sprite = leftArrow.image.sprite;
                    rect.localScale = new Vector3(-1, 1, 1);
                }
            }
            if (generated || image.color == Color.white || image.color.a <= .01f)
            {
                var blue = leftArrow && leftArrow.image ? leftArrow.image.color : Color.white;
                image.color = blue.b > blue.r && blue.a > .1f ? blue : (Color)new Color32(8, 36, 222, 255);
            }
            image.enabled = image.raycastTarget = true;
            image.preserveAspect = true;
            forwardToDesktop = rect.GetComponent<Button>();
            if (!forwardToDesktop) forwardToDesktop = rect.gameObject.AddComponent<Button>();
            forwardToDesktop.targetGraphic = image;
            forwardToDesktop.onClick.AddListener(OpenDesktopPage);
        }
        if (show)
        {
            forwardToDesktop.enabled = forwardToDesktop.interactable = true;
            forwardToDesktop.transform.SetAsLastSibling();
        }
        forwardToDesktop.gameObject.SetActive(show);
    }
    private void OnDestroy()
    {
        if (forwardToDesktop) forwardToDesktop.onClick.RemoveListener(OpenDesktopPage);
    }
    private CanvasGroup outgoing, incoming;
    private Vector2 thirdPosition;
    public bool Sliding => sliding != null;
    public void SetDesktopPage(RectTransform page)
    {
        if (thirdPage == page) { RefreshForwardArrow(); return; }
        CancelSlide();
        if (thirdPage) thirdPage.gameObject.SetActive(false);
        thirdPage = page;
        if (page)
        {
            var group=page.GetComponent<CanvasGroup>();
            if (!group) group=page.gameObject.AddComponent<CanvasGroup>();
            group.alpha=1f;
            group.interactable=true;
            group.blocksRaycasts=true;
            // A saved edit-mode preview may have been moved outside of the canvas.
            thirdPosition = page.anchorMin==Vector2.zero && page.anchorMax==Vector2.one ?
                Vector2.zero : page.anchoredPosition;
            page.gameObject.SetActive(false);
        }
        if (IsOpen) ShowPageImmediate(CurrentPage);
        else RefreshForwardArrow();
    }
    private RectTransform Page(int i) => i == 0 ? firstPage : i == 1 ? secondPage : thirdPage;
    private Vector2 Origin(int i) => i == 0 ? firstPosition : i == 1 ? secondPosition : thirdPosition;
    private void ResetPositions()
    {
        firstPage.anchoredPosition = firstPosition;
        secondPage.anchoredPosition = secondPosition;
        if (thirdPage) thirdPage.anchoredPosition = thirdPosition;
    }
    public void Next() => BeginSlide(CurrentPage + 1);
    public void Previous() => BeginSlide(CurrentPage - 1);
    private void Back() { if (menu != null) menu.ShowMainMenu(); }
    private void BeginSlide(int page)
    {
        if (!IsOpen || !captured || Sliding || page < 0 || page > (thirdPage ? 2 : 1)) return;
        sliding = StartCoroutine(Slide(page));
    }
    private IEnumerator Slide(int page)
    {
        var from = Page(CurrentPage);
        var to = Page(page);
        outgoing = from.GetComponent<CanvasGroup>();
        incoming = to.GetComponent<CanvasGroup>();
        firstInteractable = outgoing.interactable; firstBlocks = outgoing.blocksRaycasts;
        secondInteractable = incoming.interactable; secondBlocks = incoming.blocksRaycasts;
        outgoing.interactable = incoming.interactable = false;
        outgoing.blocksRaycasts = incoming.blocksRaycasts = false;
        from.SetAsLastSibling(); to.SetAsLastSibling();
        Vector2 offset = Vector2.right * Mathf.Max(1f, firstPage.rect.width) * (page - CurrentPage);
        to.anchoredPosition = Origin(page) + offset;
        to.gameObject.SetActive(true);
        float duration = Mathf.Max(.05f, slideSeconds);
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0, 1, elapsed / duration);
            from.anchoredPosition = Origin(CurrentPage) - offset * t;
            to.anchoredPosition = Origin(page) + offset * (1f - t);
            yield return null;
        }
        RestoreInteraction(); sliding = null;
        ShowPageImmediate(page);
    }
    private void RestoreInteraction()
    {
        if (outgoing) { outgoing.interactable = firstInteractable; outgoing.blocksRaycasts = firstBlocks; }
        if (incoming) { incoming.interactable = secondInteractable; incoming.blocksRaycasts = secondBlocks; }
    }
    private void CancelSlide()
    {
        if (sliding == null) return;
        StopCoroutine(sliding); sliding = null; RestoreInteraction();
    }
    public void ShowPageImmediate(int page)
    {
        Capture(); if (!captured) return;
        CancelSlide(); CurrentPage = Mathf.Clamp(page, 0, thirdPage ? 2 : 1); IsOpen = true;
        ResetPositions();
        firstPage.gameObject.SetActive(CurrentPage == 0); secondPage.gameObject.SetActive(CurrentPage == 1);
        if (thirdPage) thirdPage.gameObject.SetActive(CurrentPage == 2);
        var current=Page(CurrentPage);
        current.SetAsLastSibling();
        RefreshForwardArrow();
        JourneySettingsSfx.Bind(current, GetComponent<JourneyUIFeedback>());
        if (CurrentPage==2)
        {
            var group=current.GetComponent<CanvasGroup>();
            group.alpha=1f;
            group.interactable=group.blocksRaycasts=true;
        }
    }
    public void HideAll()
    {
        CancelSlide(); IsOpen = false;
        RefreshForwardArrow();
        if (thirdPage) thirdPage.gameObject.SetActive(false);
        if (captured) { ResetPositions(); }
        if (firstPage != null) firstPage.gameObject.SetActive(false);
        if (secondPage != null) secondPage.gameObject.SetActive(false);
    }
}
