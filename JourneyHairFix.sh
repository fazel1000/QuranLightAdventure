#!/usr/bin/env bash
# Run from the Unity project root in Git Bash. Only the boy's initial outfit changes.
set -eu
file=Assets/Game/Scripts/Wardrobe/JourneyWardrobeAppearance.cs
if [[ ! -f "$file" ]]; then
    echo "Run from the Unity project root." >&2
    exit 1
fi
if grep -q 'private const int DefaultBoyHair = 1;' "$file"; then
    echo "Hair1 is already the default."
    exit 0
fi
if grep -q 'private const int DefaultBoyHair = 3;' "$file"; then
    git apply --whitespace=nowarn - <<'PATCH'
--- a/Assets/Game/Scripts/Wardrobe/JourneyWardrobeAppearance.cs
+++ b/Assets/Game/Scripts/Wardrobe/JourneyWardrobeAppearance.cs
@@ -9,7 +9,7 @@
     public GameObject[] hatOptions = Array.Empty<GameObject>();
     public bool preserveAuthoredOutfitUntilChoice;
     public static event Action Changed;
-    private const int DefaultBoyHair = 3;
+    private const int DefaultBoyHair = 1;
     private const string Key = "JourneyOfLight.Outfit.v1";
     [Serializable] private class Outfit
     {
PATCH
else
    git apply --whitespace=nowarn - <<'PATCH'
--- a/Assets/Game/Scripts/Wardrobe/JourneyWardrobeAppearance.cs
+++ b/Assets/Game/Scripts/Wardrobe/JourneyWardrobeAppearance.cs
@@ -9,10 +9,11 @@
     public GameObject[] hatOptions = Array.Empty<GameObject>();
     public bool preserveAuthoredOutfitUntilChoice;
     public static event Action Changed;
+    private const int DefaultBoyHair = 1;
     private const string Key = "JourneyOfLight.Outfit.v1";
     [Serializable] private class Outfit
     {
-        public int[] values = { 1, 1, 1, 1, 0, 0, 0, 0 };
+        public int[] values = { 1, 1, 1, DefaultBoyHair, 0, 0, 0, 0 };
         public int[] girlColors; // Zero means the authored material, one entry per garment.
     }
     public bool isGirl;
@@ -69,9 +70,9 @@
             values = new[]
             {
                 Active("dress") ? 5 : Selected("top", 4), Selected("pants", 4),
-                Selected("shoes", 5), Selected("hair", 4),
+                Selected("shoes", 5), DefaultBoyHair,
                 Active("glasses 2") ? 2 : Active("glasses1") ? 1 : 0,
-                Active("scarf") ? 1 : 0, Active("backpack") ? 1 : 0, 0
+                0, Active("backpack") ? 1 : 0, 0
             }
         };
     }
@@ -170,8 +171,10 @@
         if (isGirl) { ApplyGirl(); return; }
         if (preserveAuthoredOutfitUntilChoice && !PlayerPrefs.HasKey(Key))
         {
-            // Fix only the lower-body visibility, preserving the actual
-            // authored clothes on the player's initial scene model.
+            // Start with visible hair while preserving the authored clothing.
+            Set("scarf", false);
+            foreach (var hatOption in hatOptions) if (hatOption) hatOption.SetActive(false);
+            for (int i = 1; i <= 4; i++) Set("hair" + i, i == DefaultBoyHair);
             ApplyBoyLowerBody(PartActive("dress"), PartActive("pants1"));
             return;
         }
PATCH
fi
echo "Hair1 is now the default. Existing saved choices are unchanged."
