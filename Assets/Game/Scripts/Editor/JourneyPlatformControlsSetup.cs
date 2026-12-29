#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class JourneyPlatformControlsSetup
{
    [MenuItem("Quran Kids/Controls/Install Desktop and Mobile Controls")]
    private static void Install() => Setup(false);

    [MenuItem("Quran Kids/Controls/Create or Show Setting Panel (3)")]
    private static void ShowPanel() => Setup(true);

    private static void Setup(bool showPanel)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("Exit Play Mode before installing platform controls."); return; }
        var scene = SceneManager.GetActiveScene();
        if (scene.name != "First Grade of Elementary School")
        { Debug.LogError("Open First Grade of Elementary School first."); return; }
        JourneyMenuController manager = null;
        Canvas canvas = null;
        foreach (var m in Object.FindObjectsByType<JourneyMenuController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (m.gameObject.scene == scene)
            { if (manager) { Debug.LogError("More than one JourneyMenuController in this scene."); return; } manager = m; }
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.gameObject.scene == scene && c.transform.Find("Main Menu Panel") && c.transform.Find("Player Buttons"))
            { if (canvas) { Debug.LogError("More than one gameplay canvas found."); return; } canvas = c; }
        if (!manager || !canvas)
        { Debug.LogError("Could not find MenuManager and its gameplay Canvas; no changes made."); return; }
        var controls = manager.GetComponent<JourneyPlatformControls>();
        if (showPanel && (!controls || !controls.EditorPage) && canvas.transform.Find("Setting Panel (3)"))
        {
            Debug.LogError("Found an unlinked Setting Panel (3). Restore its JourneyPlatformControls references before creating another.", canvas);
            return;
        }
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(showPanel ? "Show Setting Panel (3)" : "Install controls");
        if (!controls) controls = Undo.AddComponent<JourneyPlatformControls>(manager.gameObject);
        Undo.RegisterCompleteObjectUndo(controls,"Install desktop/mobile controls");
        controls.gameplayCanvas = canvas;
        if (showPanel)
        {
            if (!controls.EditorPage)
            {
                controls.BuildSettingsPreview();
                if (!controls.EditorPage) { Undo.RevertAllDownToGroup(group); return; }
                Undo.RegisterCreatedObjectUndo(controls.EditorPage.gameObject,"Create Setting Panel (3)");
                Undo.RegisterCreatedObjectUndo(controls.EditorNextArrow.gameObject,"Create navigation arrow");
            }
            else
            {
                Undo.RegisterFullObjectHierarchyUndo(controls.EditorPage.gameObject,"Update settings button sizes");
                controls.UpdateEditorPage();
            }
            var panel=controls.EditorPage;
            Undo.RecordObject(panel.gameObject,"Show Setting Panel (3)");
            panel.gameObject.SetActive(true);
            if (panel.GetSiblingIndex()!=panel.parent.childCount-1)
            {
                Undo.RegisterCompleteObjectUndo(panel.parent,"Bring settings to front");
                panel.SetAsLastSibling();
            }
            Selection.activeGameObject=panel.gameObject;
            EditorGUIUtility.PingObject(panel.gameObject);
            if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.FrameSelected();
        }
        Undo.CollapseUndoOperations(group);
        EditorUtility.SetDirty(controls);
        EditorSceneManager.MarkSceneDirty(scene);
        if (showPanel) return;
        Selection.activeGameObject = manager.gameObject;
        Debug.Log("Desktop/Mobile controls installed. Save scene. MenuManager > Journey Platform Controls > Editor Preview: Auto / Mobile / Desktop.");
    }
}
#endif
