using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(JourneyWardrobeRoom))]
public sealed class JourneyGirlWardrobe : MonoBehaviour
{
    private const string GirlSelected = "JourneyOfLight.GirlSelected.v1";
    public GameObject girlPrefab;
    public Button switchButton;
    public TMP_Text switchLabel;
    [SerializeField] private GameObject boyPortrait, girlPortrait;
    private JourneyWardrobeRoom room;
    private JourneyWardrobeAppearance boy, girl;
    private bool ready;
    private GameObject headwearRow;

    private void OnEnable()
    {
        if (switchButton) switchButton.onClick.AddListener(Toggle);
        JourneyWardrobeAppearance.Changed += RefreshHeadwear;
        JourneyLocalization.Changed += RefreshSelection;
        RefreshSelection();
        RefreshHeadwear();
    }

    private void OnDisable()
    {
        if (switchButton) switchButton.onClick.RemoveListener(Toggle);
        JourneyWardrobeAppearance.Changed -= RefreshHeadwear;
        JourneyLocalization.Changed -= RefreshSelection;
    }

    public void Initialize()
    {
        if (ready) return;
        room = GetComponent<JourneyWardrobeRoom>();
        boy = room.preview;
        if (!room.player || !boy || !girlPrefab || !switchButton || !room.gameplayModelPrefab) return;

        if (!boy.TryGetComponent<Animator>(out var boyAnimator) ||
            !girlPrefab.TryGetComponent<Animator>(out var girlAnimator) ||
            !girlAnimator.avatar || !girlAnimator.avatar.isValid || !girlAnimator.avatar.isHuman)
        {
            Debug.LogError("Check the boy preview Animator and run Tools > Journey of Light > Set Up Girl Wardrobe again.", this);
            switchButton.interactable = false;
            return;
        }
        var current = room.player.Animim.Animator;
        if (current && current.TryGetComponent<JourneyWardrobeAppearance>(out var outfit))
            outfit.ReadInitialBoyOutfit();
        var instance = Instantiate(girlPrefab, boy.transform.parent, false);
        instance.name = "Girl Preview";
        instance.SetActive(false);
        instance.transform.SetLocalPositionAndRotation(boy.transform.localPosition, boy.transform.localRotation);
        foreach (var child in instance.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = boy.gameObject.layer;
        girl = instance.GetComponent<JourneyWardrobeAppearance>();
        var previewAnimator = instance.GetComponent<Animator>();
        previewAnimator.runtimeAnimatorController = boyAnimator.runtimeAnimatorController;
        previewAnimator.applyRootMotion = false;
        previewAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        ready = true;
        if (PlayerPrefs.GetInt(GirlSelected, 0) == 1) Select(true);
        else if (room.useHodaartForPlayer) room.TryChangeGameplayModel(room.gameplayModelPrefab, true);
        RefreshSelection();
    }

    private void Toggle()
    {
        if (!ready || !room.IsOpen) return;
        Select(room.preview == boy);
    }

    private void Select(bool useGirl)
    {
        var prefab = useGirl ? girlPrefab : room.gameplayModelPrefab;
        if (!room.TryChangeGameplayModel(prefab, true)) return;

        room.preview = useGirl ? girl : boy;
        boy.gameObject.SetActive(!useGirl);
        girl.gameObject.SetActive(useGirl);
        foreach (var choice in room.wardrobePanel.GetComponentsInChildren<JourneyWardrobeChoice>(true))
        {
            choice.appearance = room.preview;
            if (choice.category == 5)
            {
                headwearRow = choice.gameObject;
                RefreshHeadwear();
            }
            else choice.gameObject.SetActive(!useGirl || girl.OptionCount(choice.category) > 0);
            choice.Refresh();
        }
        var drag = room.wardrobePanel.GetComponent<JourneyWardrobeDrag>();
        if (drag) drag.target = room.preview.transform;
        if (room.IsOpen)
        {
            var equipment = GetComponent<JourneyEquipmentWardrobe>();
            if (equipment) equipment.RefreshCharacterEquipment();
            room.FitPreviewCamera();
        }
        RefreshSelection();
        PlayerPrefs.SetInt(GirlSelected, useGirl ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void RefreshHeadwear()
    {
        if (headwearRow && room && room.preview)
            headwearRow.SetActive(!room.preview.WearingManto);
    }

    private void RefreshSelection()
    {
        if (!ready) return;
        bool useGirl = room.preview == girl;
        if (boyPortrait) boyPortrait.SetActive(!useGirl);
        if (girlPortrait) girlPortrait.SetActive(useGirl);
        if (!switchLabel) return;
        JourneyLocalizedText.Write(switchLabel, useGirl
            ? JourneyLocalization.Choose("انتخاب پسر", "Switch to boy", "اختيار الولد")
            : JourneyLocalization.Choose("انتخاب دختر", "Switch to girl", "اختيار البنت"));
    }
}
