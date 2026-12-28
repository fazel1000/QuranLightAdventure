#!/usr/bin/env bash
set -eu
cd "$(git rev-parse --show-toplevel)"
runtime=Assets/Game/Noah/JourneyArk.cs
editor=Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
if [[ ! -f "$runtime" || ! -f "$editor" ]]; then
 echo "Run this in the Unity project with TimberArk V3 installed." >&2
 exit 1
fi
if grep -Fq 'public TimberCrew timberCrew;' "$runtime" && grep -Fq 'timberCrew' "$editor"; then
 echo "Already fixed."
 exit 0
fi
patch_data() {
 cat <<'RUNTIME'
diff --git a/Assets/Game/Noah/JourneyArk.cs b/Assets/Game/Noah/JourneyArk.cs
--- a/Assets/Game/Noah/JourneyArk.cs
+++ b/Assets/Game/Noah/JourneyArk.cs
@@ -20,7 +20,7 @@
         public AudioSource sound;
         [NonSerialized] public float lastPhase;
     }
-    public TimberCrew timber;
+    public TimberCrew timberCrew;
     public Actor[] people;
     public GameObject near,far,actors;
     public Transform lift,ropes,banner,bundle,chips,crank;
@@ -185,7 +185,7 @@
         for(int i=0;i<people.Length;i++)
         {
             var a=people[i];
-            if(timber && timber.Owns(i,a.root,t,speaker==i && talkUntil>sim))continue;
+            if(timberCrew && timberCrew.Owns(i,a.root,t,speaker==i && talkUntil>sim))continue;
             if(i!=9 && !a.root.gameObject.activeSelf)continue;
             if(Application.isPlaying && i<9 && !a.body.isVisible &&
                (player.position-a.root.position).sqrMagnitude>12*12)continue;
@@ -409,7 +409,7 @@
         bool hint=false;
         for(int i=0;i<11;i++)
         {
-            if(timber && i==9){Active(buttons[i].gameObject,false);continue;}
+            if(timberCrew && i==9){Active(buttons[i].gameObject,false);continue;}
             var a=people[i];var rt=buttons[i];
             var pos=a.root.position;
             var p=view.WorldToScreenPoint(pos+Vector3.up*(1.04f*a.ratio));
RUNTIME
 if grep -Fq 'GetField("timber")' "$editor"; then
 cat <<'MENU'
diff --git a/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs b/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
--- a/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
+++ b/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
@@ -135,7 +135,7 @@
             if(Mathf.Abs(c.center.z+24.5f)<.02f && Mathf.Abs(c.size.x-3.36f)<.03f)Object.DestroyImmediate(c);
         Bench(site.transform,-27,-20.6f);Bench(site.transform,27,-20.6f);Bench(site.transform,-16,-25);
         var timber=site.gameObject.AddComponent<TimberCrew>();
-        data.GetField("timber").SetValue(site,timber);
+        data.GetField("timberCrew").SetValue(site,timber);
         timber.cast=new[]{
             Inspector(site,4,new Vector3(-27,0,-18.72f),new Vector3(-22.5f,0,-18.72f),true),
             Inspector(site,6,new Vector3(22.5f,0,-18.72f),new Vector3(27,0,-18.72f),false),
@@ -207,7 +207,7 @@
             if(EditorUtility.DisplayDialog("V3 required for gameplay","This project has an earlier JourneyArk. Install Noah V3 for NPCs, ladders and story. You can still create the timber model without gameplay.","Model only","Cancel")) ModelOnly();
             return;
         }
-        if(typeof(JourneyArk).GetField("timber")==null)
+        if(typeof(JourneyArk).GetField("timberCrew")==null)
         {
             EditorUtility.DisplayDialog("Missing V3 integration","This project has no TimberCrew field in JourneyArk.cs. Verify the original patch in this Unity project before converting.","OK");
             return;
MENU
 else
 cat <<'ORIGINAL'
diff --git a/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs b/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
--- a/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
+++ b/Assets/Game/TimberArk/Editor/TimberArkBuilder.cs
@@ -131,8 +131,8 @@
         foreach(var c in site.GetComponents<BoxCollider>())
             if(Mathf.Abs(c.center.z+24.5f)<.02f && Mathf.Abs(c.size.x-3.36f)<.03f)Object.DestroyImmediate(c);
         Bench(site.transform,-27,-20.6f);Bench(site.transform,27,-20.6f);Bench(site.transform,-16,-25);
-        site.timber=site.gameObject.AddComponent<TimberCrew>();
-        site.timber.cast=new[]{
+        site.timberCrew=site.gameObject.AddComponent<TimberCrew>();
+        site.timberCrew.cast=new[]{
             Inspector(site,4,new Vector3(-27,0,-18.72f),new Vector3(-22.5f,0,-18.72f),true),
             Inspector(site,6,new Vector3(22.5f,0,-18.72f),new Vector3(27,0,-18.72f),false),
             Inspector(site,8,new Vector3(-17.75f,0,-23.68f),new Vector3(-13.1f,0,-23.68f),true),
@@ -141,6 +141,16 @@
         site.Pose(0,0,0);
         EditorUtility.SetDirty(site);AssetDatabase.SaveAssets();
     }
+    [MenuItem("Quran Kids/Noah/Create half-built timber ark",false,1801)]
+    static void FromQuranKids(){Build();}
+
+    [MenuItem("CONTEXT/JourneyArk/Create half-built timber ark")]
+    static void FromInspector(MenuCommand command)
+    {
+        if(command.context is JourneyArk site)Selection.activeGameObject=site.gameObject;
+        Build();
+    }
+
     [MenuItem("Tools/Journey/Noah/Create half-built timber ark")]
     static void Build()
     {
@@ -149,7 +159,7 @@
         var options=scene.GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<JourneyArk>(true)).ToArray();
         var chosen=Selection.activeTransform;
         var source=chosen?chosen.GetComponentInParent<JourneyArk>():null;
-        if(!source || source.gameObject.scene!=scene || source.timber)source=options.FirstOrDefault(x=>!x.timber);
+        if(!source || source.gameObject.scene!=scene || source.timberCrew)source=options.FirstOrDefault(x=>!x.timberCrew);
         if(!source || source.people==null || source.people.Length!=11 || !source.portrait)
         {
             EditorUtility.DisplayDialog("Timber ark","Build a V3 shipyard in this scene first. Then select its root or a separate empty ArkPoint on a flat shore.","OK");
ORIGINAL
 fi
}
patch_data | git apply --ignore-space-change --check -
patch_data | git apply --ignore-space-change -
echo "Fixed CS0102. Refresh Unity and open Tools > Journey > Noah."
