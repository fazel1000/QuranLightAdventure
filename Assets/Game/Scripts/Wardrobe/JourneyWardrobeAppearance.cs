using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class JourneyWardrobeAppearance : MonoBehaviour
{
    // Same order on preview and gameplay prefab variants. Hats are optional additions.
    public GameObject[] hatOptions = Array.Empty<GameObject>();
    public bool preserveAuthoredOutfitUntilChoice;
    public static event Action Changed;
    private const int DefaultBoyHair = 1;
    private const string Key = "JourneyOfLight.Outfit.v1";
    [Serializable] private class Outfit
    {
        public int[] values = { 1, 1, 1, DefaultBoyHair, 0, 0, 0, 0 };
        public int[] girlColors; // Zero means the authored material, one entry per garment.
    }
    public bool isGirl;
    public Texture2D[] alternateTops = Array.Empty<Texture2D>();
    public Texture2D[] alternateMantos = Array.Empty<Texture2D>();
    private MaterialPropertyBlock colorBlock;
    public const int GirlColorSlot = 3; // The boy uses this row for hair.
    public bool WearingManto => isGirl && GetSelection(0) == 4;
    private const string GirlKey = "JourneyOfLight.GirlOutfit.v1";
    private static Outfit boyOutfit, girlOutfit;
    private string SaveKey => isGirl ? GirlKey : Key;
    private readonly Dictionary<string, GameObject> parts = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { boyOutfit = girlOutfit = null; Changed = null; }
    private Outfit Current
    {
        get
        {
            Outfit outfit = isGirl ? girlOutfit : boyOutfit;
            if (outfit != null) return outfit;
            try { outfit = JsonUtility.FromJson<Outfit>(PlayerPrefs.GetString(SaveKey, "")); } catch { }
            if (outfit == null || outfit.values == null || outfit.values.Length != 8) outfit = new Outfit();
            if (isGirl)
            {
                // Older saves allowed uncovered hair. Keep all other outfit choices.
                outfit.values[3] = 0;
                outfit.values[5] = 1;
                outfit.values[0] = Mathf.Clamp(outfit.values[0], 1, 4);
                if (outfit.girlColors == null || outfit.girlColors.Length != 4)
                    outfit.girlColors = new int[4];
                girlOutfit = outfit;
            }
            else boyOutfit = outfit;
            return outfit;
        }
    }
    private void Awake()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.GetComponent<Renderer>() != null) parts[t.name.Trim()] = t.gameObject;
    }
    // Seed the preview from the installed scene character before the first swap.
    public void ReadInitialBoyOutfit()
    {
        if (isGirl || !preserveAuthoredOutfitUntilChoice || PlayerPrefs.HasKey(Key)) return;
        bool Active(string name) => parts.TryGetValue(name, out var item) && item && item.activeSelf;
        int Selected(string prefix, int count)
        {
            for (int i = 1; i <= count; i++) if (Active(prefix + i)) return i;
            return 0;
        }
        boyOutfit = new Outfit
        {
            values = new[]
            {
                Active("dress") ? 5 : Selected("top", 4), Selected("pants", 4),
                Selected("shoes", 5), DefaultBoyHair,
                Active("glasses 2") ? 2 : Active("glasses1") ? 1 : 0,
                0, Active("backpack") ? 1 : 0, 0
            }
        };
    }

    private void OnEnable() { Changed += Apply; Apply(); }
    private void OnDisable() { Changed -= Apply; }
    public int GetSelection(int slot)
    {
        if (isGirl && slot == GirlColorSlot)
            return 1 + Mathf.Clamp(Current.girlColors[Current.values[0] - 1], 0, OptionCount(slot) - 1);
        return slot >= 0 && slot < 8 ? Current.values[slot] : 0;
    }
    public int OptionCount(int slot)
    {
        if (isGirl)
        {
            switch (slot)
            {
                case 0: return 4;
                case 1: case 2: return 3;
                case GirlColorSlot:
                    if (WearingManto) return 1 + alternateMantos.Length;
                    int top = GetSelection(0) - 1;
                    return top < alternateTops.Length && alternateTops[top] ? 2 : 1;
                case 5: return 1;
                default: return 0;
            }
        }
        switch (slot) { case 0: return 6; case 1: return 5; case 2: return 6; case 3: return 5; case 4: return 3; case 5: case 6: return 2; case 7: return 1 + hatOptions.Length; default: return 0; }
    }
    public void Step(int slot, int delta)
    {
        int count = OptionCount(slot); if (count < 2) return;
        int first = isGirl ? 1 : 0;
        int selection = first + ((GetSelection(slot) - first + delta) % count + count) % count;
        if (isGirl && slot == GirlColorSlot) Current.girlColors[GetSelection(0) - 1] = selection - 1;
        else Current.values[slot] = selection;
        // A head covering and hair/hat occupy the same space.
        if (slot == 5 && Current.values[5] != 0) Current.values[7] = 0;
        if (slot == 7 && Current.values[7] != 0) Current.values[5] = 0;
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(Current)); PlayerPrefs.Save(); Changed?.Invoke();
    }
    private void Set(string name, bool value) { if (parts.TryGetValue(name, out var go) && go != null) go.SetActive(value); }
    private void ApplyGirl()
    {
        bool dress = WearingManto;
        Set("Body", false);
        Set("Body_Torso", false);
        Set("Body_Arms", false);
        Set("Body_Leg", false);
        Set("Body_Hands", true);
        Set("Body_Head", true);
        Set("Body_Feet", true);
        Set("Dress", dress);
        Set("Scarf", !dress);
        for (int i = 1; i <= 3; i++)
        {
            Set("Top" + i, GetSelection(0) == i);
            Set("Pants" + i, !dress && GetSelection(1) == i);
            Set("Hair" + i, false);
            Set(i == 1 ? "Shose_1" : "Shose" + i, GetSelection(2) == i);
        }
        ApplyGarmentColor(dress ? "Dress" : "Top" + GetSelection(0));
    }

    private void ApplyGarmentColor(string part)
    {
        if (!parts.TryGetValue(part, out var item) || !item.TryGetComponent<Renderer>(out var renderer)) return;
        var material = renderer.sharedMaterial;
        if (!material || !material.HasProperty("_BaseMap")) return;
        int selection = GetSelection(GirlColorSlot);
        Texture texture = material.GetTexture("_BaseMap");
        if (selection > 1)
            texture = WearingManto ? alternateMantos[selection - 2] : alternateTops[GetSelection(0) - 1];
        if (!texture) return;
        if (colorBlock == null) colorBlock = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(colorBlock);
        colorBlock.SetTexture("_BaseMap", texture);
        renderer.SetPropertyBlock(colorBlock);
    }

    // Hodaart separates the calf mesh from the upper leg. Pants 1 and
    // the long dress cover the calves in the original authored outfits.
    // The short trousers and underwear must show the calf mesh again.
    private void ApplyBoyLowerBody(bool dress, bool longPants)
    {
        Set("body _ Leg _ lower", !dress && !longPants);
        Set("body _ Feet", true);
    }

    private bool PartActive(string name) =>
        parts.TryGetValue(name, out var item) && item != null && item.activeSelf;

    private void Apply()
    {
        if (isGirl) { ApplyGirl(); return; }
        if (preserveAuthoredOutfitUntilChoice && !PlayerPrefs.HasKey(Key))
        {
            // Start with visible hair while preserving the authored clothing.
            Set("scarf", false);
            foreach (var hatOption in hatOptions) if (hatOption) hatOption.SetActive(false);
            for (int i = 1; i <= 4; i++) Set("hair" + i, i == DefaultBoyHair);
            ApplyBoyLowerBody(PartActive("dress"), PartActive("pants1"));
            return;
        }
        int top = Mathf.Clamp(GetSelection(0), 0, 5), pants = Mathf.Clamp(GetSelection(1), 0, 4);
        bool dress = top == 5, scarf = GetSelection(5) != 0;
        int hat = Mathf.Clamp(GetSelection(7), 0, hatOptions.Length);
        for (int i = 1; i <= 4; i++) { Set("top" + i, top == i); Set("pants" + i, !dress && pants == i); Set("hair" + i, !scarf && hat == 0 && GetSelection(3) == i); }
        for (int i = 1; i <= 5; i++) Set("shoes" + i, GetSelection(2) == i);
        Set("dress", dress); Set("under wear", !dress && pants == 0);
        Set("glasses1", GetSelection(4) == 1); Set("glasses 2", GetSelection(4) == 2);
        Set("scarf", scarf); Set("backpack", GetSelection(6) != 0);
        Set("body", false); // Full-body mesh overlaps the segmented body in this package.
        Set("body _ Torso", top == 0); Set("body _ Pelvis", !dress); Set("body _ Leg", !dress);
        ApplyBoyLowerBody(dress, pants == 1);
        for (int i = 0; i < hatOptions.Length; i++) if (hatOptions[i] != null) hatOptions[i].SetActive(hat == i + 1);
    }
}
