using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class JourneyWardrobeChoice : MonoBehaviour
{
    public JourneyWardrobeAppearance appearance;
    [Range(0, 7)] public int category;
    public Button previous, next;
    public TMP_Text label;
    private static readonly string[] FA = { "لباس", "شلوار", "کفش", "مو", "عینک", "پوشش سر", "کوله", "کلاه" };
    private static readonly string[] EN = { "Top", "Pants", "Shoes", "Hair", "Glasses", "Head covering", "Backpack", "Hat" };
    private static readonly string[] AR = { "الملابس", "السروال", "الحذاء", "الشعر", "النظارات", "غطاء الرأس", "الحقيبة", "القبعة" };
    private static string GarmentColor(int garment, int index)
    {
        switch (garment)
        {
            case 1: return index == 1 ? JourneyLocalization.Choose("بنفش", "Purple", "بنفسجي")
                                     : JourneyLocalization.Choose("خاکستری", "Grey", "رمادي");
            case 2: return index == 1 ? JourneyLocalization.Choose("زرشکی", "Burgundy", "عنابي")
                                     : JourneyLocalization.Choose("قهوه‌ای", "Brown", "بني");
            case 3: return index == 1 ? JourneyLocalization.Choose("آبی", "Blue", "أزرق")
                                     : JourneyLocalization.Choose("قرمز چهارخانه", "Red plaid", "أحمر كاروهات");
            default:
                switch (index)
                {
                    case 2: return JourneyLocalization.Choose("سبز", "Green", "أخضر");
                    case 3: return JourneyLocalization.Choose("صورتی", "Pink", "وردي");
                    case 4: return JourneyLocalization.Choose("زیتونی", "Olive", "زيتوني");
                    default: return JourneyLocalization.Choose("سرمه‌ای", "Navy", "كحلي");
                }
        }
    }

    private void OnEnable()
    {
        if (previous != null) previous.onClick.AddListener(Previous);
        if (next != null) next.onClick.AddListener(Next);
        JourneyLocalization.Changed += Refresh; JourneyWardrobeAppearance.Changed += Refresh; Refresh();
    }
    private void OnDisable()
    {
        if (previous != null) previous.onClick.RemoveListener(Previous);
        if (next != null) next.onClick.RemoveListener(Next);
        JourneyLocalization.Changed -= Refresh; JourneyWardrobeAppearance.Changed -= Refresh;
    }
    private void Previous() { if (appearance != null) appearance.Step(category, -1); }
    private void Next() { if (appearance != null) appearance.Step(category, 1); }
    public void Refresh()
    {
        int count = appearance != null ? appearance.OptionCount(category) : 0;
        if (previous != null) previous.interactable = count > 1;
        if (next != null) next.interactable = count > 1;
        string name = JourneyLocalization.Choose(FA[category], EN[category], AR[category]);
        int index = appearance != null ? appearance.GetSelection(category) : 0;
        string choice = index == 0 ? JourneyLocalization.Choose("هیچ‌کدام", "None", "بدون") : index.ToString();
        if (appearance && appearance.isGirl)
        {
            if (category == JourneyWardrobeAppearance.GirlColorSlot)
            {
                name = JourneyLocalization.Choose("رنگ لباس", "Color", "لون الملابس");
                choice = GarmentColor(appearance.GetSelection(0), index);
            }
            if (category == 5)
            {
                JourneyLocalizedText.Write(label, JourneyLocalization.Choose("روسری", "Headscarf", "وشاح الرأس"));
                return;
            }
            bool dress = appearance.WearingManto;
            if (category == 0 && dress) choice = JourneyLocalization.Choose("مانتو", "Manto", "معطف طويل");
            if (dress && category == 1)
            {
                if (previous) previous.interactable = false;
                if (next) next.interactable = false;
                choice = "—";
            }
        }
        JourneyLocalizedText.Write(label, name + " : " + choice);
    }
}
